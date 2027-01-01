using Engine;
using Game;
using GameEntitySystem;

namespace OpenWorkshop;

internal sealed partial class PlatformTransport {
    // Dynamic cells are absent from the terrain raycast. Pick in the vehicle's
    // own frame, stopping at the closest real wall, actor or moving platform.
    internal bool PickVehicle(Ray3 ray,float limit,out VehicleBody? hit,out Point3 cell) {
        hit=null;
        cell=default;
        foreach (var v in m_vehicles) {
            var inverse=Matrix.Invert(v.Pose);
            var local=new Ray3(Vector3.Transform(ray.Position,inverse),Vector3.TransformNormal(ray.Direction,inverse));
            foreach (var (p,_) in v.Grid.Cells) {
                var centre=new Vector3(p);
                var box=new BoundingBox(centre-new Vector3(.5f),centre+new Vector3(.5f));
                if (local.Intersection(box) is not float distance || distance>=limit) continue;
                hit=v;
                cell=p;
                limit=distance;
            }
        }
        return hit!=null;
    }

    void InteractWithVehicle(ComponentPlayer player) {
        if (player.ComponentInput.m_playerInput.Interact is not { } ray || player.ComponentHealth.Health<=0 ||
            player.ComponentGui.ModalPanelWidget!=null || DialogsManager.HasDialogs(player.GuiWidget)) return;
        int driver=player.PlayerData.PlayerIndex;
        var miner=player.ComponentMiner;
        if (miner==null) return;
        bool spanner=StructureAssembly.Is(miner.ActiveBlockValue,Part.Spanner);
        if (!spanner && miner.ActiveBlockValue!=0 || ray.Direction.LengthSquared()<.0001f) return;
        float reach=miner.m_subsystemGameInfo.WorldSettings.GameMode==GameMode.Creative ? SettingsManager.CreativeReach : 5;
        float limit=miner.Raycast(ray,RaycastMode.Interaction) switch {
            TerrainRaycastResult t=>t.Distance,
            MovingBlocksRaycastResult m=>m.Distance,
            BodyRaycastResult b=>b.Distance,
            _=>float.MaxValue
        };
        ray=new Ray3(ray.Position,Vector3.Normalize(ray.Direction));
        if (!PickVehicle(ray,Math.Min(limit,reach+Vector3.Distance(ray.Position,player.ComponentCreatureModel.EyePosition)),
            out var body,out var p) || body==null ||
            Vector3.Distance(player.ComponentCreatureModel.EyePosition,body.World(p))>reach+.87f) return;
        int value=body.Grid.At(p);
        player.ComponentInput.m_playerInput.Interact=null;
        PlatformCommand status;
        var rig=body.Grid.Rig;
        if (!body.Parked) status=PlatformCommand.InUse;
        else if (body.TowDriver==driver) {
            body.TowDriver=-1;
            status=PlatformCommand.Unhitched;
        } else if (body.TowDriver>=0) status=PlatformCommand.InUse;
        else if (StructureAssembly.Is(value,Part.Helm)) {
            if (!spanner) status=Board(body,player);
            else if (Vector3.DistanceSquared(body.Foot,player.ComponentBody.Position)<1) status=PlatformCommand.StepOff;
            else status=Disassemble(body);
        } else if (rig.ChestAt(p) is { } chest) {
            chest.m_entity??=new Entity { m_project=m_sets.Project,m_components=[chest] };
            player.ComponentGui.ModalPanelWidget=new VehicleChestWidget(miner.Inventory,chest,
                ()=>body.Parked && body.TowDriver<0 && m_vehicles.Contains(body) &&
                    Vector3.Distance(player.ComponentBody.Position,body.World(p))<=reach+1);
            AudioManager.PlaySound(SubsystemWorkshopBlockBehavior.InteractionSound,1,0,0);
            return;
        } else if (Terrain.ExtractContents(value)==WorkshopBlock.Index &&
            (WorkshopBlock.Kind(value).IsMobileTool() || WorkshopBlock.Kind(value)==Part.Carrier)) {
            if (spanner) {
                rig.Enabled=!rig.Enabled;
                rig.StationaryPower=false;
                status=rig.Enabled ? PlatformCommand.Engaged : PlatformCommand.Disengaged;
            } else {
                rig.Enabled=true;
                rig.StationaryPower=!rig.StationaryPower;
                status=rig.StationaryPower ? PlatformCommand.ToolsOn : PlatformCommand.ToolsOff;
            }
        } else if (spanner && StructureAssembly.Is(value,Part.Truss) && body.Grid.Wheels>0) {
            foreach (var other in m_vehicles) if (other.TowDriver==driver) other.TowDriver=-1;
            body.Hitch=p;
            body.TowDriver=driver;
            rig.StationaryPower=false;
            status=PlatformCommand.Towing;
        } else status=PlatformCommand.Board;
        Notify(player,status);
        AudioManager.PlaySound(SubsystemWorkshopBlockBehavior.InteractionSound,1,0,0);
    }

    // Pull a parked chassis at walking pace. Keep its wheels on supported ground
    // and use the same collision and tool sweep as a driven vehicle.
    void Tow(VehicleBody body,SubsystemPlayers players,int steps) {
        var owner=players.ComponentPlayers.FirstOrDefault(p=>p.PlayerData.PlayerIndex==body.TowDriver);
        if (owner?.ComponentMiner==null || owner.ComponentHealth.Health<=0 || DrivenBy(body.TowDriver)!=null ||
            !StructureAssembly.Is(owner.ComponentMiner.ActiveBlockValue,Part.Spanner)) { body.TowDriver=-1; return; }
        for (int i=0;i<steps;i++) {
            var delta=owner.ComponentBody.Position-body.World(body.Hitch);
            if (delta.LengthSquared()>36) { body.TowDriver=-1; return; }
            delta.Y=0;
            float distance=delta.Length();
            if (distance<=1.6f) break;
            var next=body.Origin+delta*(Math.Min(2*WorkshopLine.Step,distance-1.6f)/distance);
            if (!ClearVehicle(body,next,body.Yaw) || !body.Grid.Modules.Any(m=>
                m.Kind is Part.Wheel or Part.Steering &&
                m_read(Terrain.ToCell(body.World(m.Position)+next-body.Origin-.501f*Vector3.UnitY)) is int floor &&
                VehicleBody.Solid(floor))) break;
            var previous=body.Pose;
            body.Origin=next;
            body.Animate(previous.Translation,body.Yaw);
            body.Grid.Rig.Move(previous,body.Pose,WorkshopLine.Step,m_work);
        }
    }
}

// Cargo belongs to the saved vehicle, so its lifetime ends on disassembly or
// departure. Reuse the host's chest layout, drag handling and inventory slots.
internal sealed class VehicleChestWidget(IInventory inventory,ComponentChest chest,Func<bool> available)
    : ChestWidget(inventory,chest) {
    public override void Update() {
        if (!available()) ParentWidget?.Children.Remove(this);
    }
}
