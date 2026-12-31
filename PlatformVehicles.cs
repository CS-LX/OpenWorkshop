using Engine;
using Game;
using TemplatesDatabase;

namespace OpenWorkshop;

internal sealed partial class PlatformTransport {
    readonly List<VehicleBody> m_vehicles=[];
    float m_vehicleTime;

    internal VehicleBody? DrivenBy(int driver) => m_vehicles.Find(v=>v.Driver==driver);

    internal PlatformCommand Launch(Station helm,int driver,out VehicleBody? vehicle,ComponentPlayer? pilot=null) {
        vehicle=null;
        if (helm.Kind!=Part.Helm || driver>=0 && DrivenBy(driver)!=null) return PlatformCommand.NeedHelm;
        var anchor=helm.Position-Point3.UnitY;
        var result=m_assembly.Trace(anchor,out var blocks,true);
        if (result!=PlatformCommand.Ready) return result;
        var grid=new VehicleGrid(blocks,helm.Face);
        result=grid.Validate();
        if (result!=PlatformCommand.Ready) return result;
        var body=new VehicleBody(grid,new Vector3(anchor)+new Vector3(.5f),helm.Face*MathF.PI/2,driver) { Pilot=pilot };
        if (pilot!=null && (pilot.ComponentBody.ParentBody!=null ||
            Vector3.DistanceSquared(pilot.ComponentBody.Position,body.Foot)>.48f*.48f)) return PlatformCommand.Board;
        var original=blocks.Select(b=>anchor+b.Offset).ToHashSet();
        if (!ClearVehicle(body,body.Origin,body.Yaw,original)) return PlatformCommand.Blocked;
        if (!Lift(anchor,blocks)) return PlatformCommand.Protected;
        m_vehicles.Add(body);
        vehicle=body;
        SeatPilot(body,0);
        return grid.Fans>0 ? PlatformCommand.Flying : PlatformCommand.Piloting;
    }

    static void SeatPilot(VehicleBody vehicle,float delta) {
        if (vehicle.Pilot?.ComponentBody is not { } body) return;
        body.Position=vehicle.Foot;
        body.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,delta)*body.Rotation;
        body.Velocity=Vector3.Zero;
        body.StandingOnBody=null;
        body.StandingOnValue=WorkshopBlock.Make(Part.Helm);
        body.StandingOnVelocity=Vector3.Zero;
    }

    // Both the launch volume and the complete parking sweep reserve headroom
    // above the helm. The vehicle must never push its driver into a ceiling.
    bool ClearVehicle(VehicleBody body,Vector3 origin,float yaw,HashSet<Point3>? original=null) {
        var rotation=Matrix.CreateRotationY(yaw);
        var ext=new Vector3(Math.Max(4,body.Grid.Radius));
        var low=origin-ext;
        var high=origin+ext;
        m_nearby.Clear();
        m_bodies?.FindBodiesInArea(new(low.X,low.Z),new(high.X,high.Z),m_nearby);
        m_others.Clear();
        m_sets.FindMovingBlocks(new(low,high),false,m_others);
        bool Clear(Point3 offset) {
            var cell=new SwingCell(origin+Vector3.TransformNormal(new Vector3(offset),rotation),rotation);
            var bounds=cell.Bounds;
            var a=Terrain.ToCell(bounds.Min+new Vector3(.0001f));
            var b=Terrain.ToCell(bounds.Max-new Vector3(.0001f));
            for (int x=a.X;x<=b.X;x++)
                for (int y=a.Y;y<=b.Y;y++)
                    for (int z=a.Z;z<=b.Z;z++) {
                        var p=new Point3(x,y,z);
                        if (original?.Contains(p)==true || m_read(p) is int v && !VehicleBody.Solid(v)) continue;
                        if (cell.Overlaps(new(new Vector3(p),new Vector3(p)+Vector3.One))) return false;
                    }
            for (int i=0;i<m_nearby.Count;i++) {
                var actor=m_nearby.Array[i];
                if (actor!=body.Pilot?.ComponentBody && actor.TerrainCollidable && cell.Overlaps(actor.BoundingBox)) return false;
            }
            for (int i=0;i<m_others.Count;i++)
                if (cell.Overlaps(m_others.Array[i].BoundingBox(false))) return false;
            return !IntersectsSwing(bounds) && !IntersectsVehicle(bounds,body);
        }
        foreach (var (p,_) in body.Grid.Cells) if (!Clear(p)) return false;
        return Clear(Point3.UnitY*2) && Clear(Point3.UnitY*3);
    }

    bool IntersectsVehicle(BoundingBox bounds,VehicleBody? ignore=null) {
        foreach (var v in m_vehicles) {
            if (v==ignore) continue;
            var pose=v.Pose;
            foreach (var (p,_) in v.Grid.Cells)
                if (new SwingCell(Vector3.Transform(new Vector3(p),pose),pose).Overlaps(bounds)) return true;
        }
        return false;
    }

    void QueryVehicles(BoundingBox bounds,DynamicArray<ComponentBody.CollisionBox> result) {
        foreach (var v in m_vehicles) {
            var r=new Vector3(v.Grid.Radius);
            if (!PlatformSafety.Overlaps(new(v.Origin-r,v.Origin+r),bounds)) continue;
            var pose=v.Pose;
            foreach (var (p,value) in v.Grid.Cells) {
                var cell=new SwingCell(Vector3.Transform(new Vector3(p),pose),pose);
                if (cell.Overlaps(bounds)) result.Add(new ComponentBody.CollisionBox { Box=cell.Bounds,BlockValue=value });
            }
        }
    }

    // A single fixed step advances less than one quarter of a cell even at
    // the outer corner. Resolve vertical contact separately so a wall cannot
    // suspend a falling vehicle or stop an aircraft descending to park.
    internal PlatformCommand StepVehicle(VehicleBody body,PilotInput input) {
        var start=body.Origin;
        float angle=body.Yaw;
        var (end,yaw)=body.Predict(input,m_read);
        var planar=new Vector3(end.X,start.Y,end.Z);
        body.Held=false;
        if (!ClearVehicle(body,planar,yaw)) {
            body.Held=true;
            body.Spin=0;
            body.Velocity=Vector3.UnitY*body.Velocity.Y;
            planar=start;
            yaw=angle;
        }
        float dy=end.Y-start.Y;
        if (dy!=0 && !ClearVehicle(body,planar+Vector3.UnitY*dy,yaw)) {
            float lo=0,hi=1;
            for (int i=0;i<10;i++) {
                float mid=(lo+hi)/2;
                if (ClearVehicle(body,planar+Vector3.UnitY*(dy*mid),yaw)) lo=mid;
                else hi=mid;
            }
            body.Held=true;
            body.Velocity.Y=0;
            dy*=lo;
            if (dy<0) body.OnGround=true;
        }
        body.Origin=planar+Vector3.UnitY*dy;
        body.Yaw=yaw;
        body.Animate(start,angle);
        SeatPilot(body,yaw-angle);
        if (body.Parking && (body.OnGround || body.Displaced>0) &&
            body.Velocity.X*body.Velocity.X+body.Velocity.Z*body.Velocity.Z<.01f && Math.Abs(body.Spin)<.05f) {
            if (TryPark(body)) return PlatformCommand.Parked;
            body.Parking=false;
            body.Target=body.Origin.Y;
            return PlatformCommand.NoBerth;
        }
        return body.Held ? PlatformCommand.Blocked : PlatformCommand.Piloting;
    }

    bool TryPark(VehicleBody body) {
        int turn=(int)MathF.Round(body.Yaw/(MathF.PI/2));
        float yaw=turn*MathF.PI/2;
        var anchor=Grid(body.Origin-new Vector3(.5f));
        if (body.Displaced>0) anchor.Y=(int)MathF.Ceiling(body.Origin.Y-.5001f);
        var target=new Vector3(anchor)+new Vector3(.5f);
        var blocks=body.Grid.Land(turn&3);
        bool supported=false;
        foreach (var block in blocks) {
            var p=anchor+block.Offset;
            if (!Air(m_read(p))) return false;
            if (m_read(p-Point3.UnitY) is int floor && Terrain.ExtractContents(floor)!=0) supported=true;
        }
        if (!supported) return false;
        float arc=Vector3.Distance(target,body.Origin)+Math.Abs(yaw-body.Yaw)*body.Grid.Radius;
        int steps=Math.Max(1,(int)MathF.Ceiling(arc/.04f));
        for (int i=1;i<=steps;i++) {
            float t=(float)i/steps;
            if (!ClearVehicle(body,Vector3.Lerp(body.Origin,target,t),body.Yaw+(yaw-body.Yaw)*t)) return false;
        }
        float delta=yaw-body.Yaw;
        body.Origin=target;
        body.Yaw=yaw;
        SeatPilot(body,delta);
        m_vehicles.Remove(body);
        foreach (var block in blocks) PlaceOrDrop(anchor+block.Offset,block.Value);
        return true;
    }

    static void Notify(ComponentPlayer player,PlatformCommand status) =>
        player.ComponentGui.DisplaySmallMessage(WorkshopBlock.Label("Platform"+status),Color.White,false,false);

    void UpdateVehicles(float dt) {
        if (m_vehicles.Count==0) return;
        m_vehicleTime+=Math.Clamp(dt,0,.25f);
        int steps=(int)(m_vehicleTime/WorkshopLine.Step);
        m_vehicleTime-=steps*WorkshopLine.Step;
        var players=m_sets.Project.FindSubsystem<SubsystemPlayers>(false);
        if (players==null) return;
        for (int i=m_vehicles.Count-1;i>=0;i--) {
            var v=m_vehicles[i];
            var pilot=players.ComponentPlayers.FirstOrDefault(p=>p.PlayerData.PlayerIndex==v.Driver);
            if (pilot==null && v.Driver>=0) { v.Pilot=null; continue; }
            if (pilot!=null && (pilot.ComponentHealth.Health<=0 || pilot.ComponentBody.ParentBody!=null ||
                Vector3.DistanceSquared(pilot.ComponentBody.Position,v.Foot)>4)) {
                v.Driver=-1;
                v.Pilot=pilot=null;
                v.Parking=true;
            }
            if (pilot==null && !v.Parking) {
                pilot=players.ComponentPlayers.FirstOrDefault(p=>p.ComponentHealth.Health>0 && p.ComponentBody.ParentBody==null &&
                    Vector3.DistanceSquared(p.ComponentBody.Position,v.Foot)<.2f);
                if (pilot==null) continue;
                v.Driver=pilot.PlayerData.PlayerIndex;
            }
            PilotInput command=default;
            if (pilot!=null) {
                if (v.Pilot==null) Notify(pilot,PlatformCommand.Resumed);
                v.Pilot=pilot;
                if (pilot.ComponentGui.ModalPanelWidget==null && !DialogsManager.HasDialogs(pilot.GuiWidget))
                    command=PilotInput.Read(ref pilot.ComponentInput.m_playerInput);
                v.Command(command);
            }
            for (int j=0;j<steps;j++) {
                var status=StepVehicle(v,command);
                if (status is PlatformCommand.Parked or PlatformCommand.NoBerth) {
                    if (pilot!=null) Notify(pilot,status);
                    break;
                }
            }
        }
    }

    public void SaveVehicles(ValuesDictionary data) {
        var vehicles=new ValuesDictionary();
        foreach (var v in m_vehicles) vehicles.SetValue(vehicles.Count.ToString(),v.Save());
        data.SetValue("Vehicles",vehicles);
    }

    public void LoadVehicles(ValuesDictionary data) {
        if (data.GetValue<ValuesDictionary?>("Vehicles",null) is not { } vehicles) return;
        foreach (var saved in vehicles) m_vehicles.Add(VehicleBody.Load((ValuesDictionary)saved.Value));
    }

    public IEnumerable<VehicleBody> VisibleVehicles(Camera camera,float range) {
        foreach (var v in m_vehicles) {
            var extent=new Vector3(v.Grid.Radius);
            if (Vector3.DistanceSquared(v.Origin,camera.ViewPosition)<(range+v.Grid.Radius)*(range+v.Grid.Radius) &&
                camera.ViewFrustum.Intersection(new BoundingBox(v.Origin-extent,v.Origin+extent))) yield return v;
        }
    }
}
