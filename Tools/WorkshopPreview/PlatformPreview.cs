using System.Xml.Linq;
using Engine;
using Game;
using GameEntitySystem;
using OpenWorkshop;
using TemplatesDatabase;

// Exercise the host moving-set implementation, including its serialized tag, terrain
// collision callbacks and velocity supplied to the player's standing contact.
internal static class PlatformPreview {
    static void Require(bool ok,string message) {
        if (!ok) throw new InvalidOperationException(message);
    }
    public static void Check(Action<WorkshopLine,IMovingBlockSet,string> photo) {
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
            project.m_subsystems.Add(new SubsystemPalette());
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
            int? Cell(Point3 p) => terrain.IsCellValid(p) &&
                terrain.GetChunkAtCell(p.X,p.Z) is { State: > TerrainChunkState.InvalidContents4 } ? terrain.GetCellValue(p) : null;
            void Set(Point3 p,int value) {
                if (veto && p==drive.Forward && value==0) return;
                terrain.SetCellValueFast(p,value);
                terrain.GetChunkAtCell(p.X,p.Z).State=TerrainChunkState.InvalidLight;
            }
            PlatformTransport Bind() => new(line,sets,Cell,Set,(p,v)=>dropped++);
            var transport=Bind();
            void Step(int count) {
                for(int i=0;i<count;i++) {
                    line.Advance(WorkshopLine.Step);
                    transport.Update();
                    sets.Update(WorkshopLine.Step);
                    transport.Update();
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
            Require(transport.Command(drive,false)=="Waiting","Platform moved without input");
            input.Wind(); input.Wind(); input.Wind();
            Step(50);
            var obstacle=start+drive.Rail*3;
            Set(obstacle,GraniteBlock.Index);
            Require(transport.Command(drive,true)=="Range" && drive.Range==3,"Range not applied");
            Require(transport.Command(drive,false)=="Blocked" && deck.All(p=>Cell(p)==tile),"Launch ignored obstruction");
            Set(obstacle,0);
            veto=true;
            Require(transport.Command(drive,false)=="Blocked" && deck.All(p=>Cell(p)==tile),"Veto lost tiles");
            veto=false;
            Require(transport.Command(drive,false)=="Changed","Did not lift off");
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
            Require(transport.Command(drive,false)=="Changed","Return failed");
            Step(30);
            Require(transport.Command(drive,false)=="Changed","Cannot reverse");
            AwaitDock(90);
            Require(drive.Dock==3,"Reversing failed");
            Require(transport.Command(drive,false)=="Changed","Second return failed");
            Set(start,GraniteBlock.Index);
            AwaitDock(350);
            Require(drive.Dock==1 && Cell(start)==GraniteBlock.Index && dropped==0,"Collision broke deck or terrain");
            Set(start,0);
            Require(transport.Command(drive,false)=="Changed","Could not return after collision");
            AwaitDock(180);
            Require(deck.All(p=>Cell(p)==tile) && dropped==0 && drive.Dock==0,"Return lost tiles");
            transport.Dispose();
            Console.WriteLine($"PASS {kind}: 3x2 tiles, veto, clearance, motion, XML reload, cutoff, reverse, collision and return.");
        }
    }
}
