using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Engine;
using Game;
using GameEntitySystem;
using OpenWorkshop;
using TemplatesDatabase;

internal static partial class PlatformPreview {
    sealed class DriverGui : ComponentGui {
        public int Notices;
        public override void DisplaySmallMessage(string text,Color color,bool blinking,bool playNotificationSound) => Notices++;
    }

    sealed class DriverBody : ComponentBody {
        public PlatformTransport Transport = null!;
        public override void UpdateImmersionData() { }
        public override void FindTerrainCollisionBoxes(BoundingBox box,DynamicArray<CollisionBox> boxes) {
            base.FindTerrainCollisionBoxes(box,boxes);
            Transport.QuerySwing(box,boxes);
        }
    }

    static void CheckVehicles(Func<ValuesDictionary,SubsystemMovingBlocks> load,Func<Point3,int?> read,
        Action<Point3,int> place,Action<VehicleBody,Dictionary<Point3,int>,string,Vector3,Vector3,float> photo) {
        CheckTractor(load,read,place,photo);
        int level=192;
        foreach (var kind in new[]{Part.Wheel,Part.Pontoon,Part.LiftFan}) {
            level+=12;
            bool wet=kind==Part.Pontoon, flying=kind==Part.LiftFan;
            var origin=new Point3(10,level,7);
            var initial=new ValuesDictionary();
            initial.SetValue("MovingBlockSets",new ValuesDictionary());
            var sets=load(initial);
            var line=new WorkshopLine(new PonderAssembly());
            int lost=0;
            bool unknown=false;
            int? Cell(Point3 p) => unknown && p.Z>=10 ? null : read(p);
            PlatformTransport Bind() => new(line,sets,Cell,place,(_,_)=>lost++);
            var transport=Bind();
            var ground=new Dictionary<Point3,int>();
            for (int x=1;x<29;x++) for (int z=1;z<29;z++) {
                var p=new Point3(x,level-1,z);
                ground[p]=wet ? WaterBlock.Index : (x==7 || x==13 ? StoneBrickBlock.Index : GraniteBlock.Index);
                place(p,ground[p]);
                if (wet) place(p-Point3.UnitY,WaterBlock.Index);
            }
            var parts=new Dictionary<Point3,int>();
            void Put(int x,int y,int z,Part part) {
                var p=origin+new Point3(x,y,z);
                parts.Add(p,WorkshopBlock.Make(part));
                place(p,parts[p]);
            }
            for (int z=-1;z<=1;z++) Put(0,0,z,Part.Truss);
            Put(0,1,0,Part.Helm);
            Put(0,1,-1,Part.Motor);
            foreach (int x in new[]{-1,1}) {
                Put(x,0,-1,kind);
                Put(x,0,1,kind==Part.Wheel ? Part.Steering : kind);
            }
            if (wet || flying) Put(0,0,-2,Part.Propeller);
            var helm=new Station(origin+Point3.UnitY,Part.Helm,0);
            var roof=origin+3*Point3.UnitY;
            place(roof,GraniteBlock.Index);
            Require(transport.Assemble(helm,out _)==PlatformCommand.Blocked &&
                parts.All(p=>read(p.Key)==p.Value),"Ceiling veto consumed frame");
            place(roof,0);
            var bodies=sets.Project.FindSubsystem<SubsystemBodies>(true);
            var rider=new DriverBody {
                Position=new Vector3(origin)+new Vector3(.5f,2,.5f),Rotation=Quaternion.Identity,
                Transport=transport,m_subsystemTerrain=sets.m_subsystemTerrain,m_subsystemBodies=bodies,
                m_subsystemMovingBlocks=sets,m_subsystemTime=sets.Project.FindSubsystem<SubsystemTime>(true),
                BoxSize=new(.7f,1.8f,.7f),MaxSmoothRiseHeight=.5f,IsGravityEnabled=true,IsGroundDragEnabled=true,
                m_entity=new Entity { m_project=sets.Project }
            };
            bodies.AddBody(rider);
            var gui=new DriverGui();
            var game=(GameWidget)RuntimeHelpers.GetUninitializedObject(typeof(GameWidget));
            game.GuiWidget=new CanvasWidget();
            var record=(PlayerData)RuntimeHelpers.GetUninitializedObject(typeof(PlayerData));
            record.PlayerIndex=2;
            record.m_gameWidget=game;
            var controls=new ComponentInput();
            var player=new ComponentPlayer {
                ComponentBody=rider,ComponentGui=gui,ComponentHealth=new ComponentHealth { Health=1 },
                PlayerData=record,ComponentInput=controls
            };
            var players=new SubsystemPlayers();
            sets.Project.m_subsystems.Add(players);
            players.m_componentPlayers.Add(player);
            var status=transport.Assemble(helm,out var v,player);
            Require(status==PlatformCommand.Assembled && v!.Parked && parts.All(p=>read(p.Key)==0),
                "Assembly failed "+kind+" "+status);
            var body=v!;
            transport.Update();
            Require(body.Parked && body.Pilot==null,"Standing on a parked vehicle took control");
            Require(transport.Board(body,player)==(flying ? PlatformCommand.Flying : PlatformCommand.Piloting),
                "Cannot board "+kind);
            int contacts=0;
            float drift=0;
            void Shoot(string name,Vector3 eye,float width,float aim=.36f,bool floor=true) {
                var deck=ground.Where(p=>floor && Math.Abs(p.Key.X+.5f-body.Origin.X)<(flying ? 3 : 7) &&
                    Math.Abs(p.Key.Z+.5f-body.Origin.Z)<(flying ? 3 : 7)).ToDictionary();
                photo(body,deck,"Vehicle-"+name,eye,body.Origin+Vector3.UnitY*aim,width);
            }
            void Step(int count,PilotInput input=default) {
                for (int i=0;i<count;i++) {
                    controls.m_playerInput=new PlayerInput {
                        Move=new(-input.Turn,0,input.Throttle),Jump=input.Climb>0 && i==0,
                        ToggleCrouch=input.Climb<0 && i==0,
                        Interact=input.Park && i==0 ? new Ray3(rider.Position,Vector3.UnitZ) : null
                    };
                    transport.Update(WorkshopLine.Step);
                    Require(controls.PlayerInput.Move==Vector3.Zero && !controls.PlayerInput.Jump && !controls.PlayerInput.Interact.HasValue,
                        "Native input not consumed by vehicle "+kind);
                    status=transport.DrivenBy(2)==null ? PlatformCommand.Parked :
                        input.Park && !body.Parking ? PlatformCommand.NoBerth : PlatformCommand.Piloting;
                    rider.Update(WorkshopLine.Step);
                    contacts++;
                    drift=Math.Max(drift,Vector3.Distance(body.Foot,rider.Position));
                    Require(drift<.002f && rider.CrushedTime==0 && StructureAssembly.Is(rider.StandingOnValue,Part.Helm),
                        $"Pilot contact {kind} {contacts} drift={drift} support={rider.StandingOnValue} crush={rider.CrushedTime}");
                    if (status is PlatformCommand.Parked or PlatformCommand.NoBerth) break;
                }
            }
            if (wet) {
                Step(270);
                Require(Math.Abs(body.Displaced-body.Grid.Mass)<.02f,"Pontoon did not settle");
                Shoot("Draft",new(5,2,-7),5.7f);
            } else if (flying) {
                Step(1,new(0,0,1));
                Step(210,new(0,0,1));
                Require(Math.Abs(body.Origin.Y-level-2.5f)<.01f,"Lift failed "+body.Origin);
                Shoot("Hover",new(5,2.45f,7),7.9f,-.48f);
            } else {
                Shoot("Road",new(5,3.3f,7),5.65f);
                unknown=true;
                Step(100,new(1,0));
                Require(body.Held && body.Origin.Z<=8.501f,"Unloaded boundary crossed");
                unknown=false;
                var bystander=new TestBody { Position=new(10.5f,level,10.35f),BoxSize=new(.7f,1.8f,.7f) };
                bodies.AddBody(bystander);
                Step(30,new(1,0));
                Require(body.Held && body.Origin.Z<=8.551f,"Vehicle crossed bystander");
                bodies.RemoveBody(bystander);
                var block=new Point3(10,level,10);
                place(block,GraniteBlock.Index);
                Step(30,new(1,0));
                Require(body.Held && body.Origin.Z<=8.501f && read(block)==GraniteBlock.Index,"Obstacle crossed");
                place(block,0);
            }
            Step(65,new(1,0));
            Step(33,new(1,.7f));
            Require(body.Yaw>.02f && body.Origin.Z>10 && !body.Held,"No steering "+kind+" "+body.Yaw+" "+body.Origin);
            Shoot(wet ? "Cruise" : flying ? "Flight" : "Turn",new(6,5,-7),6.4f,flying ? -.24f : .35f);
            Shoot(wet ? "Rudder" : flying ? "Fans" : "Linkage",wet ? new(-4,3,-7) : new(6,5,6),5.25f,.35f,false);
            var boxes=new DynamicArray<ComponentBody.CollisionBox>();
            transport.QuerySwing(new BoundingBox(body.Origin-new Vector3(.1f),body.Origin+new Vector3(.1f)),boxes);
            Require(boxes.Count==1 && StructureAssembly.Is(boxes.Array[0].BlockValue,Part.Truss),"No solid frame");
            var data=new ValuesDictionary();
            transport.SaveVehicles(data);
            XElement xml=new("Values");
            data.Save(xml);
            var restored=new ValuesDictionary();
            restored.ApplyOverrides(XElement.Parse(xml.ToString()));
            transport.Dispose();
            transport=Bind();
            transport.LoadVehicles(restored);
            rider.Transport=transport;
            var previous=body;
            body=transport.DrivenBy(2) ?? throw new Exception("Driver lost "+kind);
            Require(Vector3.Distance(previous.Origin,body.Origin)<.001f && Math.Abs(previous.Yaw-body.Yaw)<.0001f &&
                Vector3.Distance(previous.Velocity,body.Velocity)<.001f && previous.Grid.Cells.SequenceEqual(body.Grid.Cells),"XML changed "+kind);
            players.m_componentPlayers.Clear();
            transport.Update(WorkshopLine.Step);
            Require(Vector3.Distance(previous.Origin,body.Origin)<.001f,"Unattended vehicle moved");
            players.m_componentPlayers.Add(player);
            Step(42,new(1,0));
            Require(body.Pilot==player && gui.Notices==1,"Did not reconnect saved driver");
            Require(body.Origin.Z>previous.Origin.Z && !body.Held,"Did not resume "+kind);
            Step(360,new(0,0,Park:true));
            Require(status==PlatformCommand.Parked && transport.DrivenBy(2)==null && lost==0,
                $"Cannot park {kind} {body.Origin} {status} {body.Velocity} {body.Displaced}");
            var stop=body.Origin;
            float stoppedYaw=body.Yaw;
            controls.m_playerInput=default;
            for (int i=0;i<60;i++) transport.Update(WorkshopLine.Step);
            Require(body.Parked && body.Origin==stop && body.Yaw==stoppedYaw && transport.DrivenBy(2)==null &&
                body.Grid.Cells.All(c=>VehicleBody.Water(read(Terrain.ToCell(body.World(c.Key)))??0) ||
                    read(Terrain.ToCell(body.World(c.Key)))==0),"Parking snapped back to terrain");
            Require(transport.PickVehicle(new Ray3(body.Foot+Vector3.UnitY,-Vector3.UnitY),4,out var parked,out var hit) &&
                parked==body && hit==Point3.UnitY,"Cannot target parked helm");
            Require(transport.Board(body,player)==(flying ? PlatformCommand.Flying : PlatformCommand.Piloting),"Reboard failed");
            Step(360,new(0,0,Park:true));
            bodies.RemoveBody(rider);
            var anchor=Terrain.ToCell(body.Origin);
            if (body.Displaced>0) anchor.Y=(int)MathF.Ceiling(body.Origin.Y-.5001f);
            Require(transport.Disassemble(body)==PlatformCommand.Dismantled,"Manual disassembly failed "+kind);
            Require(body.Grid.Land((int)MathF.Round(body.Yaw/(MathF.PI/2))).All(b=>read(anchor+b.Offset)==b.Value) &&
                ground.All(p=>read(p.Key)==p.Value),"Destructive parking "+kind);
            transport.Dispose();
            sets.Project.m_subsystems.Remove(players);
            Console.WriteLine($"PASS {kind}: {contacts} pilot contacts, drift {drift:F6}, board, headroom, steer, rider, collision, XML resume, park without snapping, reboard, dismantle {anchor}, {parts.Count} cells, 0 drops.");
        }
    }
}
