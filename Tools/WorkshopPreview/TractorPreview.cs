using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Engine;
using Game;
using GameEntitySystem;
using OpenWorkshop;
using SCIENEW;
using TemplatesDatabase;

internal static partial class PlatformPreview {
    sealed class TractorEyes : ComponentCreatureModel {
        public override void AnimateCreature() { }
    }

    static void CheckTractor(Func<ValuesDictionary,SubsystemMovingBlocks> load,Func<Point3,int?> read,
        Action<Point3,int> place,Action<VehicleBody,Dictionary<Point3,int>,string,Vector3,Vector3,float> photo) {
        var initial=new ValuesDictionary();
        initial.SetValue("MovingBlockSets",new ValuesDictionary());
        var sets=load(initial);
        var line=new WorkshopLine(new PonderAssembly());
        int lost=0;
        var start=new Point3(12,240,7);
        Point3 P(int x,int y,int z)=>start+new Point3(x,y,z);
        var field=new List<Point3>();
        for (int x=-10;x<=14;x++) for (int z=-5;z<=20;z++) {
            field.Add(P(x,-1,z));
            place(P(x,-1,z),DirtBlock.Index);
        }
        var entities=new SubsystemBlockEntities();
        sets.Project.m_subsystems.Add(entities);
        bool veto=false;
        void Set(Point3 p,int value) {
            if (veto && StructureAssembly.Is(value,Part.Motor)) return;
            if (entities.GetBlockEntity(p) is { } old) {
                var slots=old.Entity.FindComponent<ComponentChest>();
                lost+=Enumerable.Range(0,slots.SlotsCount).Sum(slots.GetSlotCount);
                entities.OnEntityRemoved(old.Entity);
            }
            place(p,value);
            if (Terrain.ExtractContents(value)!=ChestBlock.Index) return;
            var holder=new ComponentBlockEntity { Coordinates=p };
            var chest=new ComponentChest();
            var entity=new Entity { m_project=sets.Project,m_components=[holder,chest] };
            holder.m_entity=chest.m_entity=entity;
            for (int i=0;i<16;i++) chest.m_slots.Add(new());
            entities.OnEntityAdded(entity);
        }
        PlatformTransport Bind()=>new(line,sets,read,Set,(_,_)=>lost++);
        var transport=Bind();
        void Put(int x,int y,int z,Part kind,int face=0)=>Set(P(x,y,z),WorkshopBlock.Make(kind,face));
        for (int z=-1;z<=1;z++) Put(0,0,z,Part.Truss);
        Put(0,1,0,Part.Helm);
        Put(0,1,-1,Part.Motor);
        foreach (int side in new[]{-1,1}) {
            Put(side,0,0,Part.Truss);
            Put(side,0,-1,Part.Wheel);
            Put(side,0,1,Part.Steering);
            for (int i=2;i<=3;i++) {
                Put(side*i,0,0,Part.Carrier);
                Put(side*i,1,0,Part.Tiller,2);
            }
        }
        var helm=new Station(start+Point3.UnitY,Part.Helm,0);
        Require(transport.UseSpanner(new Station(start,Part.Truss,0),out int count,out int mass,out int capacity)==PlatformCommand.Ready &&
            count==19 && mass==52 && capacity==64,"Wrench omitted the vehicle or tools");
        var status=transport.Assemble(helm,out var v);
        Require(status==PlatformCommand.Assembled && v!.Parked && v.Grid.Rig.Parts.Count==8,"Tractor: "+status);
        var body=v!;
        var visibility=SettingsManager.VisibilityRange;
        SettingsManager.VisibilityRange=128;
        var eyes=new TractorEyes();
        var players=new SubsystemPlayers();
        sets.Project.m_subsystems.Add(players);
        var game=(GameWidget)RuntimeHelpers.GetUninitializedObject(typeof(GameWidget));
        game.GuiWidget=new CanvasWidget();
        game.WidgetsHierarchyInput=new(WidgetInputDevice.None);
        var record=(PlayerData)RuntimeHelpers.GetUninitializedObject(typeof(PlayerData));
        record.PlayerIndex=6;
        record.m_gameWidget=game;
        var bag=new ComponentInventory { m_entity=new Entity { m_project=sets.Project } };
        bag.m_entity.m_components=[bag];
        for (int i=0;i<40;i++) bag.m_slots.Add(new());
        var miner=new ComponentMiner {
            Inventory=bag, m_subsystemTerrain=sets.m_subsystemTerrain, m_subsystemMovingBlocks=sets,
            m_subsystemBodies=sets.Project.FindSubsystem<SubsystemBodies>(true),
            m_subsystemGameInfo=new SubsystemGameInfo { WorldSettings=new WorldSettings { GameMode=GameMode.Survival } }
        };
        var gui=new DriverGui { m_modalPanelContainerWidget=new CanvasWidget() };
        var pilot=new ComponentPlayer {
            ComponentBody=new ComponentBody(), ComponentInput=new ComponentInput(), ComponentGui=gui,
            PlayerData=record, ComponentHealth=new ComponentHealth { Health=1 },ComponentCreatureModel=eyes,ComponentMiner=miner
        };
        gui.m_componentPlayer=miner.ComponentPlayer=pilot;
        miner.ComponentCreature=pilot;
        players.m_componentPlayers.Add(pilot);
        void Tap(Point3 cell,bool wrench=false,bool intercepted=true) {
            var top=body.World(cell)+Vector3.UnitY*2;
            eyes.m_eyePosition=top;
            bag.m_slots[0]=new() { Value=wrench ? WorkshopBlock.Make(Part.Spanner) : 0, Count=wrench ? 1 : 0 };
            pilot.ComponentInput.m_playerInput=new PlayerInput { Interact=new Ray3(top,-Vector3.UnitY) };
            if (!intercepted)
                Require(miner.Raycast(new Ray3(top,-Vector3.UnitY),RaycastMode.Interaction) is TerrainRaycastResult,
                    "Terrain missing from native raycast");
            transport.Update();
            Require(pilot.ComponentInput.PlayerInput.Interact.HasValue!=intercepted,"Failed picking "+cell);
            pilot.ComponentInput.m_playerInput=default;
        }
        pilot.ComponentBody.Position=body.Foot;
        place(start+2*Point3.UnitY,GraniteBlock.Index);
        Tap(Point3.UnitY,intercepted:false);
        Require(body.Parked,"Clicked through a ceiling");
        place(start+2*Point3.UnitY,0);
        Tap(new Point3(2,1,0),true);
        Require(!body.Grid.Rig.Enabled && body.Parked,"Tool clutch");
        Tap(new Point3(2,1,0),true);
        Require(body.Grid.Rig.Enabled,"Tool clutch did not re-engage");
        Tap(Point3.UnitY);
        Require(transport.DrivenBy(6)==body && body.Pilot==pilot,"Tractor helm");
        int Soil()=>field.Count(p=>read(p)==SoilBlock.Index);
        void Shoot(string name,Vector3 eye,float width) {
            var deck=field.Where(p=>Math.Abs(p.X+.5f-body.Origin.X)<9 && Math.Abs(p.Z+.5f-body.Origin.Z)<10)
                .ToDictionary(p=>p,p=>read(p)!.Value);
            photo(body,deck,"Tractor-"+name,eye,body.Origin-new Vector3(0,.1f,1.65f),width);
        }
        void Drive(float throttle,float turn,int count) {
            for (int i=0;i<count;i++) transport.StepVehicle(body,new(throttle,turn));
            Require(!body.Held,"Stalled tractor "+body.Origin);
        }
        Require(Soil()==0,"Boarding tilled the ground");
        for (int i=0;i<420 && body.Origin.Z<13.6f;i++) Drive(1,0,1);
        Require(body.Origin.Z>=13.6f,"Tractor did not get moving");
        int rows=Terrain.ToCell(body.Origin).Z-start.Z+1;
        foreach (int x in new[]{-3,-2,2,3})
            for (int i=0;i<rows;i++) Require(read(P(x,-1,i-1))==SoilBlock.Index,"Missed furrow "+x+","+i);
        Require(Soil()==4*rows,"Tilled outside the four working lanes");
        Shoot("Rows",new(4,7,-11),10.1f);
        Drive(1,1,94);
        Require(body.Yaw>.05f && Soil()>4*rows,"Tools stopped when steering "+body.Yaw);
        Shoot("Turn",new(2,10,-8),11.2f);
        Drive(-1,0,110);
        Require(Vector3.Dot(body.Velocity,Vector3.TransformNormal(Vector3.UnitZ,body.Pose))<0,"Reverse failed");
        body.Command(new(0,0,Park:true));
        for (int i=0;i<360 && !body.Parked;i++) transport.StepVehicle(body,default);
        Require(body.Parked && lost==0,"Tractor would not park");
        var before=body;
        int total=Soil();
        var data=new ValuesDictionary();
        transport.SaveVehicles(data);
        XElement xml=new("Values");
        data.Save(xml);
        var restored=new ValuesDictionary();
        restored.ApplyOverrides(XElement.Parse(xml.ToString()));
        transport.Dispose();
        transport=Bind();
        transport.LoadVehicles(restored);
        Require(transport.PickVehicle(new Ray3(before.Foot+Vector3.UnitY,-Vector3.UnitY),4,out var parked,out var hit) &&
            hit==Point3.UnitY && parked!.Parked && Vector3.Distance(parked.Origin,before.Origin)<.0001f &&
            Math.Abs(parked.Yaw-before.Yaw)<.0001f && Soil()==total,"Parked pose lost on XML reload");
        body=parked!;
        veto=true;
        Require(transport.Disassemble(body)==PlatformCommand.Protected && body.Parked,"Veto lost tractor");
        veto=false;
        Require(transport.Disassemble(body)==PlatformCommand.Dismantled && lost==0,"Tractor dismantle");
        Console.WriteLine($"PASS Tractor: {body.Grid.Cells.Count()} cells, mass {body.Grid.Mass}, 4 x {rows} straight, {total} soil including turn and reverse, parked yaw {body.Yaw:F3}, XML, veto and dismantle.");
        // Remount a loaded chest in place of one tiller on the disassembled frame.
        int quarter=(int)MathF.Round(body.Yaw/(MathF.PI/2));
        var anchor=Terrain.ToCell(body.Origin);
        var local=new Point3(3,1,0);
        var rotation=SwingLoad.Rotation(Point3.UnitY,quarter);
        Point3 At(Point3 offset)=>anchor+SwingLoad.Rotated(offset,rotation);
        void Mount(int x,int y,Part kind,int face) {
            var member=SwingLoad.Land(new MovingBlock { Offset=new Point3(x,y,0),Value=WorkshopBlock.Make(kind,face) },rotation);
            Set(anchor+member.Offset,member.Value);
        }
        var box=At(local);
        Mount(-3,1,Part.Saw,3);
        Mount(-2,1,Part.Grab,2);
        Mount(2,1,Part.Mill,2);
        Mount(4,0,Part.Carrier,0);
        Mount(4,1,Part.Drill,1);
        var log=At(new(-4,1,0));
        var rock=At(new(5,1,0));
        var feed=At(new(-2,1,-1));
        Set(log,OakWoodBlock.Index);
        Set(rock,GraniteBlock.Index);
        Set(feed,ChestBlock.Index);
        int steel=ItemsBlockManager.GetItemID("SteelIngot");
        int plate=ItemsBlockManager.GetItemID("SteelPlate");
        var supply=entities.GetBlockEntity(feed).Entity.FindComponent<ComponentChest>();
        supply.AddSlotItems(0,steel,2);
        Set(box,Terrain.MakeBlockValue(ChestBlock.Index,0,1));
        ComponentChest Box()=>entities.GetBlockEntity(box).Entity.FindComponent<ComponentChest>();
        Box().AddSlotItems(7,GlassBlock.Index,21);
        helm=new Station(anchor+Point3.UnitY,Part.Helm,WorkshopBlock.Face(read(anchor+Point3.UnitY)!.Value));
        Require(transport.Assemble(helm,out v)==PlatformCommand.Assembled && v!.Grid.Rig.ChestAt(local)?.GetSlotCount(7)==21 &&
            entities.GetBlockEntity(box)==null && lost==0,"Chest spilled on assembly");
        body=v!;
        pilot.ComponentBody.Position=body.World(local)-Vector3.UnitY;
        Tap(local);
        Require(gui.ModalPanelWidget is ChestWidget panel && panel.m_componentChest.GetSlotCount(7)==21,"Cannot open local chest");
        gui.ModalPanelWidget=null;
        if (gui.m_modalPanelAnimationData!=null) gui.EndModalPanelAnimation();
        var button=new Point3(-2,1,0);
        Tap(button);
        Require(body.Grid.Rig.StationaryPower,"Stationary power refused");
        float phase=body.Grid.Rig.Parts.First().Turns;
        for (int i=0;i<65;i++) transport.Update();
        Require(body.Grid.Rig.Parts.First().Turns>phase && body.Parked,"Parked work failed");
        var workstation=field.Where(p=>Math.Abs(p.X+.5f-body.Origin.X)<10 && Math.Abs(p.Z+.5f-body.Origin.Z)<9)
            .ToDictionary(p=>p,p=>read(p)!.Value);
        workstation[feed]=read(feed)!.Value;
        photo(body,workstation,"Tractor-Workshop",new(4,6,12),body.Origin+new Vector3(.5f,.55f,0),10.4f);
        var cargo=body.Grid.Rig.ChestAt(local)!;
        Require(read(rock)==0 && read(log)==0 && supply.GetSlotCount(0)==1 &&
            Enumerable.Range(0,cargo.SlotsCount).Any(i=>cargo.GetSlotValue(i)==plate && cargo.GetSlotCount(i)==1) &&
            Enumerable.Range(0,cargo.SlotsCount).Sum(cargo.GetSlotCount)==24,
            "Tools failed to share the vehicle chest or ran twice");
        Console.WriteLine("PASS tools: parked drill, saw, grab and mill, one steel plate, two harvested items, 21 untouched.");
        Tap(button);
        Require(!body.Grid.Rig.StationaryPower,"Parking did not release tool power");
        XElement manifest=new("Values");
        body.Save().Save(manifest);
        var saved=new ValuesDictionary();
        saved.ApplyOverrides(XElement.Parse(manifest.ToString()));
        var copy=VehicleBody.Load(saved);
        Require(copy.Grid.Rig.ChestAt(local)?.GetSlotCount(7)==21 &&
            Enumerable.Range(0,cargo.SlotsCount).Sum(copy.Grid.Rig.ChestAt(local)!.GetSlotCount)==24,"Chest not saved");
        veto=true;
        Require(transport.Disassemble(body)==PlatformCommand.Protected && body.Grid.Rig.ChestAt(local)?.GetSlotCount(7)==21,
            "Veto lost cargo");
        veto=false;
        pilot.ComponentBody.Position=body.Foot;
        Tap(Point3.UnitY,true);
        Require(read(anchor)==0 && body.Parked,"Dismantled underfoot");
        pilot.ComponentBody.Position=body.Foot+Vector3.UnitZ*3;
        Tap(Point3.UnitY,true);
        Require(StructureAssembly.Is(read(anchor),Part.Truss) && Box().GetSlotCount(7)==21 &&
            Box().GetSlotValue(7)==GlassBlock.Index && lost==0,"Cargo lost on handover");
        Console.WriteLine("PASS Cargo: 21 items retained in slot 7 across assembly, save, veto and disassembly, 0 drops.");
        Require(transport.Assemble(helm,out v)==PlatformCommand.Assembled,"Cannot reassemble tow test");
        body=v!;
        var hitch=new Point3(0,0,1);
        var towStart=body.Origin;
        pilot.ComponentBody.Position=body.World(hitch)+new Vector3(0,0,3);
        Tap(hitch,true);
        for (int i=0;i<50;i++) transport.Update();
        Require(body.TowDriver==6 && body.Parked && body.Origin.Z>towStart.Z+.5f,"Tow failed");
        Tap(hitch,true);
        Require(body.TowDriver<0 && lost==0,"Unhitch failed");
        Console.WriteLine("PASS Tow: native input, blocked pick, clutch, parked power, chest, wrench safety and tow.");
        var pivot=new Station(P(-5,-1,-2),Part.Turntable,0) { Speed=1, Range=1 };
        line.Add(pivot);
        Set(pivot.Position,WorkshopBlock.Make(Part.Turntable));
        Put(-5,0,-2,Part.Truss);
        Put(-4,0,-2,Part.Carrier);
        Put(-4,1,-2,Part.Tiller);
        total=Soil();
        Require(transport.Command(pivot,false)==PlatformCommand.Changed,"Pivot rejected tiller");
        for (int i=0;i<240 && pivot.Swing!=null;i++) transport.Update();
        Require(pivot.Dock==1 && Soil()>=total+2 &&
            StructureAssembly.Is(read(P(-5,1,-3)),Part.Tiller),"Pivot did not work along arc "+Soil()+" "+total);
        Console.WriteLine($"PASS Pivot: one quarter turn, {Soil()-total} soil cells, seated tiller.");
        transport.Dispose();
        SettingsManager.VisibilityRange=visibility;
        sets.Project.m_subsystems.Remove(players);
        sets.Project.m_subsystems.Remove(entities);
    }
}
