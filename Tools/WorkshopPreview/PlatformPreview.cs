using System.Xml.Linq;
using Engine;
using Game;
using GameEntitySystem;
using OpenWorkshop;
using TemplatesDatabase;

// Exercise the host moving-set implementation, including its serialized tag, terrain
// collision callbacks and velocity supplied to the player's standing contact.
internal static partial class PlatformPreview {
    static void Require(bool ok,string message) {
        if (!ok) throw new InvalidOperationException(message);
    }
    // Dry workshop. All body collision, gravity and surface velocity use the host.
    sealed class TestBody : ComponentBody {
        public override void UpdateImmersionData() { }
    }

    public static void Check(TextWriter trace,Action<WorkshopLine,IMovingBlockSet,string> photo,
        Action<WorkshopLine,IMovingBlockSet,ComponentBody,Point3,string> inspect,
        Action<WorkshopLine,IMovingBlockSet?,Dictionary<Point3,int>,string,Vector3,Vector3,float> mobile,
        Action<VehicleBody,Dictionary<Point3,int>,string,Vector3,Vector3,float> vehicle) {
        trace.WriteLine("drive,tick,hz,travel,x,y,z,footError,grounded,crushed,state");
        foreach (var kind in new[]{Part.Hoist,Part.Traverse}) {
            using var terrain=new Terrain();
            terrain.AllocateChunk(0,0).State=TerrainChunkState.Valid;
            var project=new Project();
            var textures=new SubsystemAnimatedTextures {
                m_subsystemBlocksTexture = new SubsystemBlocksTexture { BlocksTexture = BlocksTexturesManager.DefaultBlocksTexture }
            };
            var world=new SubsystemTerrain { Terrain=terrain, SubsystemAnimatedTextures=textures };
            project.m_subsystems.Add(world);
            project.m_subsystems.Add(textures);
            project.m_subsystems.Add(new SubsystemSky());
            project.m_subsystems.Add(new SubsystemTime { m_gameTimeDelta = WorkshopLine.Step });
            project.m_subsystems.Add(new SubsystemFurnitureBlockBehavior());
            project.m_subsystems.Add(new SubsystemPalette { m_colors=WorldPalette.DefaultColors });
            var bodies=new SubsystemBodies();
            project.m_subsystems.Add(bodies);
            var data=new ValuesDictionary();
            data.SetValue("MovingBlockSets",new ValuesDictionary());
            SubsystemMovingBlocks Load(ValuesDictionary values) {
                var host=new SubsystemMovingBlocks { m_project=project };
                host.Load(values);
                return host;
            }
            var sets=Load(data);
            var line=new WorkshopLine(new PonderAssembly());
            var drive=new Station(new(6,10,6),kind,0);
            var input=new Station(new(5,10,6),Part.Drive,0);
            line.Add(drive);
            line.Add(input);
            int dropped=0;
            bool veto=false;
            Point3? protectedLanding=null;
            int? Cell(Point3 p) => terrain.IsCellValid(p) &&
                terrain.GetChunkAtCell(p.X,p.Z) is { State: > TerrainChunkState.InvalidContents4 } ? terrain.GetCellValue(p) : null;
            void Set(Point3 p,int value) {
                if ((veto && p==drive.Forward && value==0) || (p==protectedLanding && value!=0)) return;
                terrain.SetCellValueFast(p,value);
                terrain.GetChunkAtCell(p.X,p.Z).State=TerrainChunkState.InvalidLight;
            }
            PlatformTransport Bind() => new(line,sets,Cell,Set,(p,v)=>dropped++);
            var transport=Bind();
            var clock=project.FindSubsystem<SubsystemTime>(true);
            ComponentBody? rider=null;
            void Step(int count) {
                for(int i=0;i<count;i++) {
                    float dt=clock.GameTimeDelta;
                    line.Advance(dt);
                    transport.Update(dt);
                    sets.Update(dt);
                    transport.SyncPoses();
                    rider?.Update(dt);
                }
            }
            int tile=WorkshopBlock.Make(Part.Platform);
            var start=drive.Forward;
            // Small decks use the same capture rule in both axes. Reject a fourth
            // column as a unit and never remove tiles while checking the outline.
            for (int x = 0; x < 4; x++) {
                for (int z = 0; z < 3; z++) Set(start + new Point3(x, 0, z), tile);
                int? count = transport.Collect(start)?.Count;
                Require(count == (x < 3 ? 3 * (x + 1) : null), "Wrong deck size limit");
            }
            for (int x = 0; x < 4; x++)
                for (int z = 0; z < 3; z++) Set(start + new Point3(x, 0, z), 0);
            List<Point3> deck=[];
            for (int x=-1;x<=1;x++) for(int z=0;z<2;z++) {
                var cell=start+new Point3(x,0,z);
                deck.Add(cell);
                Set(cell,tile);
            }
            Set(deck[1],0);
            Require(transport.Collect(start)==null,"Incomplete raft moved");
            Set(deck[1],tile);
            Require(transport.Command(drive,false)==PlatformCommand.Waiting,"Platform moved without input");
            input.Wind(); input.Wind(); input.Wind();
            Step(50);
            var obstacle=start+drive.Rail*3;
            Set(obstacle,GraniteBlock.Index);
            Require(transport.Command(drive,true)==PlatformCommand.Range && drive.Range==3,"Range not applied");
            Require(transport.Command(drive,false)==PlatformCommand.Blocked && deck.All(p=>Cell(p)==tile),"Launch ignored obstruction");
            Set(obstacle,0);
            veto=true;
            Require(transport.Command(drive,false)==PlatformCommand.Blocked && deck.All(p=>Cell(p)==tile),"Veto lost tiles");
            veto=false;
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Did not lift off");
            IMovingBlockSet Active() => sets.FindMovingBlocks(PlatformTransport.Id,drive.Position) ??
                throw new Exception($"Lost {kind} at {drive.Displacement}");
            Require(Active().Blocks.Count==6 && deck.All(p=>Cell(p)==0),"Duplicate platform");
            int sample = 0;
            void AdvanceTo(float distance) {
                for (int i = 0; i < 400 && drive.Displacement < distance; i++) {
                    // Sample the real moving set by position, including after the reload.
                    if (drive.Displacement >= sample / 8f)
                        photo(line, Active(), $"{kind}-travel-{sample++:00}");
                    Step(1);
                }
            }
            AdvanceTo(.71f);
            Require(Active().CurrentVelocity.Length()>0 && drive.Displacement>.7f,"No moving contact");
            photo(line,Active(),kind+"-low");
            var saved=new ValuesDictionary();
            sets.Save(saved);
            WorkshopState.Write(saved,line.Stations);
            XElement xml=new("Values");
            saved.Save(xml);
            var restored=new ValuesDictionary();
            restored.ApplyOverrides(XElement.Parse(xml.ToString()));
            var pos=Active().Position;
            transport.Dispose();
            sets=Load(restored);
            line=new WorkshopLine(new PonderAssembly());
            foreach (var station in WorkshopState.Read(restored)) line.Add(station);
            drive=line.At(drive.Position)!;
            input=line.At(input.Position)!;
            transport=Bind();
            Require(Active().Position==pos && Active().Blocks.Count==6,"Load moved deck");
            input.Disengaged=true;
            Step(110);
            var stopped=Active().Position;
            Step(24);
            Require(Active().Position==stopped,"No brake");
            input.Disengaged=false;
            AdvanceTo(2.35f);
            photo(line,Active(),kind+"-high");
            AdvanceTo(2.95f);
            Require(sample == 24, "Missing travel frame");
            void AwaitDock(int maxSteps) {
                for (int i = 0; i < maxSteps && drive.PlatformAttached; i++) Step(1);
                Require(!drive.PlatformAttached, $"{kind} still moving at {drive.Displacement}, charge {input.Winding}s");
            }
            AwaitDock(160);
            Require(drive.Dock==3 && deck.All(p=>Cell(p+drive.Rail*3)==tile),"Dock failed");
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Return failed");
            Step(30);
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Cannot reverse");
            AwaitDock(90);
            Require(drive.Dock==3,"Reversing failed");
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Second return failed");
            Set(start,GraniteBlock.Index);
            AwaitDock(350);
            Require(drive.Dock==1 && Cell(start)==GraniteBlock.Index && dropped==0,"Collision broke deck or terrain");
            Set(start,0);
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Could not return after collision");
            AwaitDock(180);
            Require(deck.All(p=>Cell(p)==tile) && dropped==0 && drive.Dock==0,"Return lost tiles");
            // Launch from the edge of a real chunk with one column in its neighbour.
            foreach (var cell in deck) Set(cell,0);
            line.Remove(drive.Position);
            line.Remove(input.Position);
            drive=new Station(new(15,10,6),kind,0) { Range=3 };
            input=new Station(new(14,10,6),Part.Drive,0);
            line.Add(drive);
            line.Add(input);
            input.Wind(); input.Wind(); input.Wind();
            start=drive.Forward;
            deck.Clear();
            var neighbour=terrain.AllocateChunk(1,0);
            neighbour.State=TerrainChunkState.Valid;
            for (int x=-1;x<=1;x++) for (int z=0;z<2;z++) {
                var cell=start+new Point3(x,0,z);
                deck.Add(cell);
                Set(cell,tile);
            }
            Step(40);
            var feet=new Vector3(start)+new Vector3(.5f,PlatformSafety.DeckHeight,.5f);
            rider=new TestBody {
                m_subsystemTerrain=world, m_subsystemBodies=bodies, m_subsystemMovingBlocks=sets,
                m_subsystemTime=project.FindSubsystem<SubsystemTime>(true),
                Position=feet, BoxSize=new(.7f,1.8f,.7f), MaxSmoothRiseHeight=.5f,
                IsGravityEnabled=true, IsGroundDragEnabled=true, TerrainCollidable=true,
                m_entity=new Entity { m_project=project }
            };
            bodies.AddBody(rider);
            Step(2);
            Require(rider.StandingOnValue==tile,"No initial foot contact");
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Seam launch failed");
            float error=0;
            int samples=0;
            void Ride(int n) {
                for (int i=0;i<n;i++) {
                    Step(1);
                    Vector3 expected=feet+new Vector3(drive.Rail)*drive.Displacement;
                    float drift=Vector3.Distance(rider.Position,expected);
                    var p=rider.Position;
                    trace.WriteLine(FormattableString.Invariant($"{kind},{++samples},{1/clock.GameTimeDelta:F0},{drive.Displacement:F6},{p.X:F6},{p.Y:F6},{p.Z:F6},{drift:F7},{rider.StandingOnValue==tile},{rider.CrushedTime},{drive.State}"));
                    error=Math.Max(error,drift);
                    Require(error<.002f && rider.CrushedTime==0 && rider.StandingOnValue==tile,
                        $"{kind} rider drift {error} at {drive.Displacement} actual {rider.Position}, expected {expected}");
                }
            }
            Ride(20);
            var pause=Active().Position;
            neighbour.State=TerrainChunkState.InvalidContents4;
            Ride(15);
            Require(Active().Position==pause && Active().CurrentVelocity==Vector3.Zero,"Straddled an unloaded column");
            neighbour.State=TerrainChunkState.Valid;
            line.Remove(drive.Position);
            Ride(8);
            Require(Active().Position==pause && Active().Blocks.Count==6,"Sleeping owner lost deck");
            line.Add(drive);
            Ride(8);
            Require(Active().Position!=pause,"Deck failed to wake up");
            Point3 barrier=start+(kind==Part.Hoist ? new Point3(0,4,0) : new Point3(0,1,3));
            Set(barrier,GraniteBlock.Index);
            for (int i=0;i<320 && Active().CurrentVelocity.Length()>0;i++) Ride(1);
            var held=Active().Position;
            Ride(10);
            Require(Active().Position==held && drive.Displacement>1 && drive.State==Condition.Held && Cell(barrier)==GraniteBlock.Index,
                $"No passenger safety stop at {drive.Displacement}");
            inspect(line,Active(),rider,barrier,kind+"-brake");
            Set(barrier,0);
            for (int i=0;i<220 && drive.PlatformAttached;i++) Ride(1);
            Require(drive.Dock==3 && !drive.PlatformAttached && rider.StandingOnValue==tile,$"Rider dismounted at arrival {kind} dock={drive.Dock} attached={drive.PlatformAttached} standing={rider.StandingOnValue} y={rider.Position.Y} speed={rider.Velocity.Y} dist={drive.Displacement}");
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Rider return failed");
            clock.m_gameTimeDelta=1f/30f;
            Ride(12);
            var transit=new ValuesDictionary();
            sets.Save(transit);
            WorkshopState.Write(transit,line.Stations);
            var midTrip=new XElement("Values");
            transit.Save(midTrip);
            var resume=new ValuesDictionary();
            resume.ApplyOverrides(XElement.Parse(midTrip.ToString()));
            transport.Dispose();
            sets=Load(resume);
            line=new WorkshopLine(new PonderAssembly());
            foreach (var station in WorkshopState.Read(resume)) line.Add(station);
            drive=line.At(drive.Position)!;
            input=line.At(input.Position)!;
            transport=Bind();
            rider.m_subsystemMovingBlocks=sets;
            rider.StandingOnValue=null;
            rider.Velocity=rider.StandingOnVelocity=Vector3.Zero;
            var bystander=new TestBody {
                BoxSize=new(.7f,1.8f,.7f),
                Position=feet+new Vector3(1,kind==Part.Hoist ? -1.28f : -.24f,0)
            };
            bodies.AddBody(bystander);
            Ride(2);
            for (int i=0;i<380 && Active().CurrentVelocity.Length()>0;i++) Ride(1);
            var safe=Active().Position;
            Ride(10);
            Require(Active().Position==safe && drive.State==Condition.Held && drive.Displacement>.5f,
                $"Did not brake for bystander at {drive.Displacement}");
            bodies.RemoveBody(bystander);
            for (int i=0;i<420 && drive.PlatformAttached;i++) Ride(1);
            Require(!drive.PlatformAttached && drive.Dock==0 && deck.All(p=>Cell(p)==tile) && dropped==0,
                "Seam did not return all tiles");
            clock.m_gameTimeDelta=WorkshopLine.Step;
            bodies.RemoveBody(rider);
            rider=null;
            input.Wind(); input.Wind();
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Recovery launch failed");
            Step(15);
            neighbour.State=TerrainChunkState.InvalidContents4;
            transport.Detach(drive);
            Step(3);
            Require(dropped==0 && sets.MovingBlockSetEnumerable.Single().Blocks.Count==6,"Partial unload during dismantling");
            var parked=new ValuesDictionary();
            sets.Save(parked);
            var file=new XElement("Values");
            parked.Save(file);
            var loaded=new ValuesDictionary();
            loaded.ApplyOverrides(XElement.Parse(file.ToString()));
            transport.Dispose();
            sets=Load(loaded);
            transport=Bind();
            neighbour.State=TerrainChunkState.Valid;
            Step(3);
            Require(!sets.MovingBlockSetEnumerable.Any() && deck.All(p=>Cell(p)==tile) && dropped==0,
                "Orphan recovery lost or duplicated tiles");
            input.Wind(); input.Wind();
            Step(5);
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Veto landing did not launch");
            protectedLanding=deck[1]+drive.Rail*drive.Range;
            AwaitDock(480);
            Require(dropped==1 && Cell(protectedLanding.Value)==0 &&
                deck.Count(p=>Cell(p+drive.Rail*drive.Range)==tile)==5 &&
                !sets.MovingBlockSetEnumerable.Any(),"Protected landing duplicated or discarded stock");
            Console.WriteLine($"PASS {kind}: protected landing returned five placed tiles and one loose tile.");
            Console.WriteLine($"PASS {kind}: native rider {samples} ticks at 60/30 Hz, drift {error:F6}, seam pause, owner sleep, passenger and bystander clearance, return and orphan XML.");
            transport.Dispose();
            Console.WriteLine($"PASS {kind}: 3x2 tiles, veto, clearance, motion, XML reload, cutoff, reverse, collision and return.");
            protectedLanding=null;
            CheckFrame(kind,Load,Cell,Set,photo);
            if (kind==Part.Traverse) {
                terrain.AllocateChunk(0,1).State=TerrainChunkState.Valid;
                CheckUnits(Load,Cell,Set,photo);
                CheckMobile(Load,Cell,Set,mobile);
                terrain.AllocateChunk(1,1).State=TerrainChunkState.Valid;
                CheckVehicles(Load,Cell,Set,vehicle);
            }
        }
    }
}
