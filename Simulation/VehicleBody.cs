using Engine;
using Game;
using TemplatesDatabase;

namespace OpenWorkshop;

internal readonly record struct PilotInput(float Throttle,float Turn,int Climb=0,bool Park=false) {
    // Consume only locomotion and the release gesture. Looking, inventory and
    // the host's remapped keyboard, pad and touch inputs stay in the host.
    public static PilotInput Read(ref PlayerInput input) {
        var move=input.Move;
        bool park=input.Interact.HasValue || input.ToggleMount;
        var command=new PilotInput(Math.Clamp(move.Z,-1,1),-Math.Clamp(move.X,-1,1),
            input.Jump ? 1 : input.ToggleCrouch ? -1 : 0,park);
        input.Move=input.CrouchMove=Vector3.Zero;
        input.Jump=input.ToggleCrouch=input.ToggleMount=input.ToggleCreativeFly=false;
        input.Interact=null;
        return command;
    }
}

// One sparse local block world per vehicle. +Z is always the nose, regardless
// of the bearing on which it was built. Terrain owns none of these cells in flight.
internal sealed class VehicleGrid {
    readonly Dictionary<Point3,int> m_cells=[];
    public IEnumerable<KeyValuePair<Point3,int>> Cells => m_cells;
    public int At(Point3 p) => m_cells.GetValueOrDefault(p);
    public readonly List<Station> Modules=[];
    public readonly MobileRig Rig;
    public readonly float Mass;
    public readonly Vector3 Center;
    public readonly float YawInertia;
    public readonly float Radius;
    public readonly int Fans;
    public readonly int Floats;
    public readonly int Props;
    public readonly int Wheels;
    public readonly int Motors;
    public readonly int Helms;

    public VehicleGrid(IEnumerable<MovingBlock> blocks,int face) {
        var local=SwingLoad.Rotation(Point3.UnitY,-face);
        foreach (var b in blocks) {
            var cell=SwingLoad.Land(b,local);
            m_cells.Add(cell.Offset,cell.Value);
            var offset=new Vector3(cell.Offset);
            float m=StructureAssembly.Mass(cell.Value);
            Mass+=m;
            Center+=offset*m;
            Radius=Math.Max(Radius,offset.Length()+.87f);
            if (Terrain.ExtractContents(cell.Value)!=WorkshopBlock.Index) continue;
            var kind=WorkshopBlock.Kind(cell.Value);
            if (!kind.IsVehicle()) continue;
            Modules.Add(new Station(cell.Offset,kind,WorkshopBlock.Face(cell.Value)));
            switch (kind) {
                case Part.Helm: Helms++; break;
                case Part.Motor: Motors++; break;
                case Part.Wheel or Part.Steering: Wheels++; break;
                case Part.Pontoon: Floats++; break;
                case Part.Propeller: Props++; break;
                case Part.LiftFan: Fans++; break;
            }
        }
        Rig=new MobileRig(m_cells.Select(c=>new MovingBlock { Offset=c.Key, Value=c.Value }));
        if (Mass<=0) throw new ArgumentException("Empty vehicle");
        Center/=Mass;
        foreach (var (offset,value) in m_cells) {
            var d=new Vector3(offset)-Center;
            YawInertia+=StructureAssembly.Mass(value)*(d.X*d.X+d.Z*d.Z+1f/6);
        }
    }

    public PlatformCommand Validate() {
        if (Helms!=1 || !StructureAssembly.Is(At(Point3.UnitY),Part.Helm)) return PlatformCommand.NeedHelm;
        if (Motors==0) return PlatformCommand.NeedMotor;
        if (At(Point3.UnitY*2)!=0 || At(Point3.UnitY*3)!=0) return PlatformCommand.Blocked;
        foreach (var s in Modules) {
            if (s.Kind is Part.Wheel or Part.Steering && ((s.Face&1)!=0 || s.Position.Y!=0) ||
                s.Kind==Part.Propeller && s.Face!=0 || s.Kind==Part.Pontoon && s.Position.Y!=0)
                return PlatformCommand.AlignWheel;
        }
        if (Fans>0 && Fans*VehicleBody.FanCapacity<=Mass ||
            Floats>0 && Floats*VehicleBody.FloatCapacity<=Mass) return PlatformCommand.Heavy;
        return Wheels>=2 || Props>0 && (Floats>0 || Fans>0) ? PlatformCommand.Ready : PlatformCommand.NeedRunningGear;
    }

    public List<MovingBlock> Land(int quarters) {
        var turn=SwingLoad.Rotation(Point3.UnitY,quarters);
        return m_cells.Select(c=>SwingLoad.Land(new MovingBlock { Offset=c.Key,Value=c.Value },turn)).ToList();
    }
}

// Upright rigid body. Translation uses the centre of mass, steering applies
// torque about it. Pitch and roll are constrained for the standing pilot.
internal sealed class VehicleBody(VehicleGrid grid,Vector3 origin,float yaw,int driver) {
    public const float FanCapacity=8f, FloatCapacity=7.5f;
    public const float TireRadius=.471f;
    const float Gravity=9.81f;
    public readonly VehicleGrid Grid=grid;
    public Vector3 Origin=origin;
    public Vector3 Velocity;
    public float Yaw=yaw;
    public float Spin;
    public float Steering;
    public float Rotor;
    public float Elevation=origin.Y;
    public float Target=origin.Y;
    public int Driver=driver;
    public bool Parking;
    public bool Parked => Driver<0 && !Parking;
    public int TowDriver=-1;
    public Point3 Hitch;
    public bool OnGround;
    public float Displaced;
    public bool Held;
    public ComponentPlayer? Pilot;
    public Vector3 Foot => Origin+new Vector3(0,1.5f,0);
    public Matrix Pose => Matrix.CreateRotationY(Yaw)*Matrix.CreateTranslation(Origin);
    public Vector3 World(Point3 local) => Vector3.Transform(new Vector3(local),Pose);
    public Vector3 Local(Vector3 world) => Vector3.Transform(world,Matrix.Invert(Pose));

    public static bool Water(int value) => Terrain.ExtractContents(value)==WaterBlock.Index;
    public static bool Solid(int value) => Terrain.ExtractContents(value)!=0 && !Water(value);
    public void Command(PilotInput input) {
        if (input.Park) Parking=true;
        if (Grid.Fans>0 && !Parking && input.Climb!=0)
            Target=Math.Clamp(Target+input.Climb,Elevation-12,Elevation+12);
    }

    // Integrate a 1/60 s step. The world resolves the proposed pose against
    // voxels and living bodies before accepting it.
    public (Vector3 Origin,float Yaw) Predict(PilotInput command,Func<Point3,int?> read) {
        const float dt=WorkshopLine.Step;
        float throttle=Parking ? 0 : command.Throttle;
        float steer=Parking ? 0 : command.Turn;
        Steering+=Math.Clamp(steer*.46f-Steering,-dt*1.8f,dt*1.8f);
        var basis=Matrix.CreateRotationY(Yaw);
        var front=Vector3.TransformNormal(Vector3.UnitZ,basis);
        var lateral=Vector3.TransformNormal(Vector3.UnitX,basis);
        var com=Vector3.TransformNormal(Grid.Center,basis);
        float forward=Vector3.Dot(Velocity,front);
        float side=Vector3.Dot(Velocity,lateral);
        float torque=0;
        var force=Vector3.Zero;
        int contacts=0;
        Displaced=0;
        OnGround=false;
        foreach (var (offset,value) in Grid.Cells) {
            var point=World(offset);
            var below=Terrain.ToCell(point-Vector3.UnitY*.5003f);
            int floor=read(below) ?? 0;
            if (Solid(floor) && point.Y-.5f>=below.Y+.99f) OnGround=true;
            if (Terrain.ExtractContents(value)!=WorkshopBlock.Index) continue;
            var kind=WorkshopBlock.Kind(value);
            if (kind==Part.Pontoon) {
                // Measure the submerged fraction of this one-cell hull.
                float bottom=point.Y-.5f;
                var low=Terrain.ToCell(point-Vector3.UnitY*.4999f);
                for (int i=0;i<2;i++) {
                    var p=low+Point3.UnitY*i;
                    if (Water(read(p) ?? 0))
                        Displaced+=FloatCapacity*Math.Max(0,Math.Min(bottom+1,p.Y+1)-Math.Max(bottom,p.Y));
                }
            }
            if (kind is not (Part.Wheel or Part.Steering) || !Solid(floor) || point.Y-.5f<below.Y+.99f) continue;
            contacts++;
            var lever=point-Origin-com;
            var wheel=kind==Part.Steering ? Matrix.CreateRotationY(Yaw+Steering) : basis;
            var roll=Vector3.TransformNormal(Vector3.UnitZ,wheel);
            var axle=Vector3.TransformNormal(Vector3.UnitX,wheel);
            var v=Velocity+Vector3.Cross(Vector3.UnitY*Spin,lever);
            float slip=Vector3.Dot(v,axle);
            float traction=throttle*27-Vector3.Dot(v,roll)*(Parking ? 34 : 4.8f);
            var push=roll*traction-axle*Math.Clamp(45*slip,-42,42);
            force+=push;
            torque+=Vector3.Cross(lever,push).Y;
        }
        bool fluid=Displaced>0 || Grid.Fans>0 && !OnGround;
        if (fluid) {
            foreach (var s in Grid.Modules) {
                if (s.Kind!=Part.Propeller) continue;
                var rudder=Matrix.CreateRotationY(Yaw-Steering);
                var push=Vector3.TransformNormal(Vector3.UnitZ,rudder)*throttle*78;
                force+=push;
                torque+=Vector3.Cross(World(s.Position)-Origin-com,push).Y;
            }
            // Differential lift fan control also permits a hovering turn.
            if (Grid.Fans>0) torque+=steer*Grid.Fans*16;
        }
        force-=front*forward*(Parking ? 75 : fluid ? 14 : 2)+lateral*side*(fluid ? 38 : 5);
        float lift=0;
        if (Grid.Fans>0) {
            float demand=Parking ? Gravity+4*(-1.4f-Velocity.Y) : Gravity+9*(Target-Origin.Y)-5*Velocity.Y;
            lift=Math.Clamp(demand*Grid.Mass,0,Grid.Fans*FanCapacity*Gravity);
        }
        force.Y=lift+(Displaced-Grid.Mass)*Gravity-Velocity.Y*Displaced*5;
        Velocity+=force*(dt/Grid.Mass);
        Velocity.Y=Math.Clamp(Velocity.Y,-4,4);
        if (OnGround && Velocity.Y<0) Velocity.Y=0;
        var flat=new Vector3(Velocity.X,0,Velocity.Z);
        if (flat.LengthSquared()>36) Velocity=flat*(6/flat.Length())+Vector3.UnitY*Velocity.Y;
        Spin+=dt*(torque/Grid.YawInertia-Spin*(Parking ? 10 : contacts>0 ? 1.8f : 2.6f));
        Spin=Math.Clamp(Spin,-1.32f,1.32f);
        float next=Yaw+Spin*dt;
        var end=Origin+com+Velocity*dt-Vector3.TransformNormal(Grid.Center,Matrix.CreateRotationY(next));
        return (end,next);
    }

    public void Animate(Vector3 start,float oldYaw) {
        var rot=Matrix.CreateRotationY(Yaw);
        var forward=Vector3.TransformNormal(Vector3.UnitZ,rot);
        Rotor=(Rotor+(2+Math.Abs(Vector3.Dot(Velocity,forward))*.6f)*WorkshopLine.Step)%1;
        foreach (var module in Grid.Modules) {
            if (module.Kind is Part.Wheel or Part.Steering) {
                float steer=module.Kind==Part.Steering ? Steering : 0;
                var tread=Vector3.TransformNormal(Vector3.UnitZ,Matrix.CreateRotationY(Yaw+steer));
                var old=start+Vector3.TransformNormal(new Vector3(module.Position),Matrix.CreateRotationY(oldYaw));
                float distance=Vector3.Dot(World(module.Position)-old,tread);
                module.Turns=(module.Turns+(module.Face==2 ? -1 : 1)*distance/(MathF.Tau*TireRadius))%1;
                module.Steer=steer;
            } else {
                module.Turns=Rotor;
                module.Steer=module.Kind==Part.Propeller ? -Steering : Steering;
            }
        }
    }

    public ValuesDictionary Save() {
        var data=new ValuesDictionary();
        Grid.Rig.Save(data);
        data.SetValue("Origin",Origin);
        data.SetValue("Velocity",Velocity);
        data.SetValue("Yaw",Yaw);
        data.SetValue("Spin",Spin);
        data.SetValue("Steer",Steering);
        data.SetValue("Rotor",Rotor);
        data.SetValue("HomeY",Elevation);
        data.SetValue("GoalY",Target);
        data.SetValue("Pilot",Driver);
        data.SetValue("Park",Parking);
        data.SetValue("Displaced",Displaced);
        var cells=new ValuesDictionary();
        foreach (var (p,v) in Grid.Cells) {
            var cell=new ValuesDictionary();
            cell.SetValue("P",p);
            cell.SetValue("V",v);
            var module=Grid.Modules.Find(s=>s.Position==p);
            if (module!=null) cell.SetValue("Turns",module.Turns);
            cells.SetValue(cells.Count.ToString(),cell);
        }
        data.SetValue("Cells",cells);
        return data;
    }

    public static VehicleBody Load(ValuesDictionary data) {
        List<MovingBlock> blocks=[];
        var angles=new Dictionary<Point3,float>();
        foreach (var entry in data.GetValue<ValuesDictionary>("Cells")) {
            var item=(ValuesDictionary)entry.Value;
            var p=item.GetValue<Point3>("P");
            blocks.Add(new MovingBlock { Offset=p,Value=item.GetValue<int>("V") });
            angles[p]=item.GetValue("Turns",0f);
        }
        var grid=new VehicleGrid(blocks,0);
        grid.Rig.Restore(data);
        var body=new VehicleBody(grid,data.GetValue<Vector3>("Origin"),data.GetValue<float>("Yaw"),data.GetValue<int>("Pilot")) {
            Velocity=data.GetValue<Vector3>("Velocity"),Spin=data.GetValue<float>("Spin"),
            Steering=data.GetValue<float>("Steer"),Rotor=data.GetValue<float>("Rotor"),
            Elevation=data.GetValue<float>("HomeY"),Target=data.GetValue<float>("GoalY"),Parking=data.GetValue("Park",false),
            Displaced=data.GetValue("Displaced",0f)
        };
        foreach (var part in grid.Modules) {
            part.Turns=angles[part.Position];
            part.Steer=part.Kind==Part.Propeller ? -body.Steering : part.Kind==Part.Steering ? body.Steering : 0;
        }
        return body;
    }
}
