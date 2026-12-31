using System.Xml.Linq;
using Engine;
using Game;
using GameEntitySystem;
using OpenWorkshop;
using SCIENEW;
using TemplatesDatabase;

internal static partial class PlatformPreview {
    // Exercise the real chest callbacks, moving-block identity, XML persistence
    // and production recipes against a row of six distinct work cells.
    static void CheckMobile(Func<ValuesDictionary,SubsystemMovingBlocks> load,Func<Point3,int?> read,
        Action<Point3,int> place,Action<WorkshopLine,IMovingBlockSet?,Dictionary<Point3,int>,string,Vector3,Vector3,float> photo) {
        int level=139;
        foreach (var kind in new[]{Part.Mill,Part.Drill,Part.Saw,Part.Grab,Part.Tiller}) {
            level+=10;
            var initial=new ValuesDictionary();
            initial.SetValue("MovingBlockSets",new ValuesDictionary());
            var sets=load(initial);
            var project=sets.Project;
            var world=sets.m_subsystemTerrain;
            var entities=new SubsystemBlockEntities();
            project.m_subsystems.Add(entities);
            project.m_subsystems.Add(sets);
            if (project.FindSubsystem<SubsystemAudio>()==null) project.m_subsystems.Add(new SubsystemAudio());
            var chestHandler=new SubsystemChestBlockBehavior { m_subsystemBlockEntities=entities };
            var registry=new SubsystemBlockBehaviors {
                m_blockBehaviorsByContents=Enumerable.Repeat(Array.Empty<SubsystemBlockBehavior>(),BlocksManager.Blocks.Length).ToArray()
            };
            registry.m_blockBehaviorsByContents[ChestBlock.Index]=[chestHandler];
            world.m_subsystemBlockBehaviors=registry;
            var line=new WorkshopLine(new PonderAssembly());
            Dictionary<Point3,int> props=[];
            bool denyLanding=false,denyLift=false;
            int drops=0;
            Point3 P(int x,int y,int z)=>new(x,level+y,z);
            void Set(Point3 p,int value) {
                place(p,value);
                if (Terrain.ExtractContents(value)==WorkshopBlock.Index) {
                    line.Add(new Station(p,WorkshopBlock.Kind(value),WorkshopBlock.Face(value)));
                } else {
                    line.Remove(p);
                    if (value==0) props.Remove(p); else props[p]=value;
                }
            }
            void Move(Point3 p,int value,MovingBlock member) {
                if (value==0 ? denyLift : denyLanding) return;
                int before=read(p)!.Value;
                Set(p,value);
                world.ChangeCellToBehavior(p.X,p.Y,p.Z,before,value,member);
            }
            PlatformTransport Bind()=>new(line,sets,read,Set,(_,_)=>drops++,Move);
            ComponentChest Chest(Point3 p,ValuesDictionary? restored=null) {
                var holder=new ComponentBlockEntity { Coordinates=p };
                var chest=new ComponentChest();
                var entity=new Entity { m_project=project, m_components=[holder,chest] };
                holder.m_entity=chest.m_entity=entity;
                if (restored==null) {
                    Set(p,Terrain.MakeBlockValue(ChestBlock.Index,0,1));
                    for (int j=0;j<16;j++) chest.m_slots.Add(new());
                } else {
                    holder.Load(restored,null!);
                    chest.Load(restored,null!);
                }
                entities.OnEntityAdded(entity);
                return chest;
            }
            Station Add(Point3 p,Part part,int face=0) {
                Set(p,WorkshopBlock.Make(part,face));
                return line.At(p)!;
            }
            var drive=Add(P(5,0,6),Part.RackDrive);
            var input=Add(P(4,0,6),Part.Drive,1);
            for (int z=7;z<=11;z++) Add(P(5,0,z),z==11 ? Part.EndStop : Part.Rack);
            Add(P(5,1,6),Part.Truss);
            Add(P(6,1,6),Part.Carrier);
            Add(P(7,1,6),Part.Carrier);
            Add(P(7,2,6),kind,1);
            var source=P(6,2,6);
            var onboard=Chest(source);
            int steel=ItemsBlockManager.GetItemID("SteelIngot");
            int plate=ItemsBlockManager.GetItemID("SteelPlate");
            if (kind==Part.Mill) onboard.AddSlotItems(0,steel,9);
            // A solid base under the guide, receiving bay and adjacent work lane.
            for (int x=4;x<=8;x++) for (int z=5;z<=13;z++) Set(P(x,-1,z),BasaltBlock.Index);
            for (int x=6;x<=7;x++) for (int z=12;z<=13;z++) Set(P(x,0,z),StoneBrickBlock.Index);
            var shoe=Add(P(6,1,12),Part.PowerDock,2);
            var hatch=Add(P(7,1,12),Part.ItemDock,2);
            var dockMotor=Add(P(6,1,13),Part.Drive,2);
            var receiver=Chest(P(7,1,13));
            var sources=new List<ComponentChest>();
            for (int z=6;z<=11;z++) {
                if (kind is Part.Saw or Part.Drill or Part.Grab) {
                    Set(P(8,0,z),StoneBrickBlock.Index);
                    Set(P(8,1,z),kind==Part.Saw ? PlanksBlock.Index : GraniteBlock.Index);
                }
                if (kind==Part.Drill) Set(P(8,2,z),GraniteBlock.Index);
                if (kind==Part.Saw) Set(P(8,2,z),OakWoodBlock.Index);
                if (kind==Part.Grab) {
                    var box=Chest(P(8,2,z));
                    box.AddSlotItems(3,steel,2);
                    sources.Add(box);
                }
                if (kind==Part.Tiller) Set(P(8,0,z),DirtBlock.Index);
            }
            int Total(ComponentChest c)=>Enumerable.Range(0,c.SlotsCount).Sum(c.GetSlotCount);
            int Count(ComponentChest c,int item)=>Enumerable.Range(0,c.SlotsCount).Where(i=>c.GetSlotValue(i)==item).Sum(c.GetSlotCount);
            var transport=Bind();
            void Tick(int count) {
                for (int i=0;i<count;i++) {
                    line.Advance(WorkshopLine.Step);
                    transport.Update();
                    sets.Update(WorkshopLine.Step);
                    transport.SyncPoses();
                }
            }
            IMovingBlockSet? SetNow()=>sets.FindMovingBlocks(PlatformTransport.Id,drive.Position);
            void Shot(string name,Vector3 eye,Vector3 target,float width) =>
                photo(line,SetNow(),props,"Mobile-"+kind+"-"+name,eye,target+Vector3.UnitY*level,width);
            input.Wind(); input.Wind(); input.Wind(); Tick(40);
            denyLift=true;
            Require(transport.Command(drive,false)==PlatformCommand.Blocked && SetNow()==null &&
                entities.GetBlockEntity(source)!=null && line.At(P(7,2,6))?.Kind==kind,"Vetoed chest broke frame");
            denyLift=false;
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Launch failed "+kind);
            Require(entities.GetBlockEntity(source)==null && entities.m_movingBlockEntities.Count==1,"Original chest still seated");
            void Till(float target) {
                for (int i=0;i<1800 && drive.Displacement<target;i++) Tick(1);
                Require(drive.Displacement>=target,$"{kind} stopped at {drive.Displacement}");
            }
            Till(.37f);
            if (kind==Part.Grab) {
                // A reversal before reaching pitch one cannot grab from it.
                Require(transport.Command(drive,false)==PlatformCommand.Changed,"Reverse refused");
                Tick(8);
                Require(Total(sources[0])==1 && Total(onboard)==1 && Total(sources[1])==2,
                    "Partial reversal reached into next cell");
                Require(transport.Command(drive,false)==PlatformCommand.Changed,"Resume refused");
            }
            Till(1.36f);
            Shot("run",new(7,7,-5),new(6.72f,1.42f,9.26f),10.1f);
            Till(1.965f);
            Shot("reach",kind==Part.Grab ? new(1,9,-3) : new(2.3f,3.7f,-8),new(7.74f,2f,8.58f),4.22f);
            Till(2.11f);
            Shot("tool",kind==Part.Mill ? new(5,7,-5) : new(4,3,-8),
                new(7.38f,kind==Part.Tiller ? 1.62f : 2.14f,8.54f),kind==Part.Tiller ? 4.75f : 4.12f);
            var oldHolder=onboard.Entity.FindComponent<ComponentBlockEntity>();
            Require(oldHolder.Position==SetNow()!.Position+new Vector3(1,1,0),"Entity position lost moving offset");
            int stock=Total(onboard);
            var data=new ValuesDictionary();
            sets.Save(data);
            WorkshopState.Write(data,line.Stations);
            oldHolder.Save(data,null!);
            onboard.Save(data,null!);
            data.SetValue("SlotsCount",onboard.SlotsCount);
            XElement xml=new("Values");
            data.Save(xml);
            var loaded=new ValuesDictionary();
            loaded.ApplyOverrides(XElement.Parse(xml.ToString()));
            transport.Dispose();
            entities.OnEntityRemoved(onboard.Entity);
            project.m_subsystems.Remove(sets);
            sets=load(loaded);
            project.m_subsystems.Add(sets);
            onboard=Chest(source,loaded);
            var saved=WorkshopState.Read(loaded).ToDictionary(s=>s.Position);
            var previous=line;
            line=new WorkshopLine(new PonderAssembly());
            foreach (var s in previous.Stations)
                line.Add(saved.GetValueOrDefault(s.Position) ?? new Station(s.Position,s.Kind,s.Face));
            drive=line.At(drive.Position)!;
            shoe=line.At(shoe.Position)!;
            hatch=line.At(hatch.Position)!;
            dockMotor=line.At(dockMotor.Position)!;
            transport=Bind();
            Require(drive.WorkedAt==2 && entities.GetBlockEntity(SetNow()!.Blocks.Single(b=>Terrain.ExtractContents(b.Value)==ChestBlock.Index))
                ?.Entity==onboard.Entity && Total(onboard)==stock,"XML chest identity or stock lost");
            Tick(1);
            Require(Total(onboard)==stock,"Reload double stroke");
            denyLanding=true;
            Till(4.8f);
            Tick(90);
            Require(SetNow()!=null && entities.m_movingBlockEntities.Count==1 && drops==0,"Failed docking ejected cargo");
            denyLanding=false;
            Tick(4);
            Require(SetNow()==null && entities.GetBlockEntity(P(6,2,11))?.Entity==onboard.Entity &&
                entities.m_movingBlockEntities.Count==0 && drive.Dock==5,"Native chest failed to land");
            Require(Total(receiver)==0 && hatch.Speed==0,"Unpowered loading shoe");
            if (kind==Part.Mill) Require(Count(onboard,plate)==6 && Count(onboard,steel)==3 && Total(onboard)==9,"Pressing failed");
            if (kind is Part.Drill or Part.Saw)
                Require(Enumerable.Range(6,6).All(z=>read(P(8,2,z))==0) && Total(onboard)==6,kind+" failed to harvest six");
            if (kind==Part.Grab) Require(sources.All(c=>Total(c)==1) && Count(onboard,steel)==6,"Grab duplicated or missed a cell");
            if (kind==Part.Tiller) Require(Enumerable.Range(6,6).All(z=>read(P(8,0,z))==SoilBlock.Index),"Tilling failed");
            dockMotor.Wind(); dockMotor.Wind();
            if (kind==Part.Mill) {
                var second=Add(P(8,1,11),Part.PowerDock,3);
                var auxiliary=Add(P(9,1,11),Part.Drive,3);
                auxiliary.Wind();
                Tick(85);
                Require(second.Speed>0 && shoe.Speed>0 && hatch.State==Condition.Conflict && Total(receiver)==0,
                    "Two live power shoes ran one row");
                line.Rotate(second,0);
                Tick(2);
                line.Remove(second.Position); line.Remove(auxiliary.Position);
                place(second.Position,0); place(auxiliary.Position,0);
            }
            Tick(26);
            Require(shoe.Speed>0 && line.At(P(7,2,11))!.Speed==shoe.Speed && hatch.Speed>0,"Missing shore drive");
            Shot("dock",new(8,7,3),new(6.72f,1.5f,11.9f),6.97f);
            Shot("shoe",new(8,1,.5f),new(7.5f,1.45f,11.94f),3.47f);
            Tick(540);
            if (kind==Part.Mill)
                Require(Count(receiver,plate)==9 && Total(receiver)==9 && Total(onboard)==0,"Freight sent unrolled ingots");
            else if (kind!=Part.Grab) Require(Total(onboard)==0 && Total(receiver)==(kind==Part.Tiller ? 0 : 6),"Freight mismatch "+kind);
            else Require(Total(receiver)==7 && Total(onboard)==0 && Total(sources.Last())==0,"Stationary grab missed last source");
            line.Rotate(shoe,1);
            Tick(2);
            Require(hatch.Speed==0 && line.At(P(7,2,11))!.Speed==0,"Unplugged power did not stop tool");
            Require(drops==0,"Cargo dropped");
            // Keep something in the last slot on the way back to check the
            // position binding after another launch and two arrivals.
            onboard.AddSlotItems(15,PlanksBlock.Index,3);
            input=line.At(input.Position)!;
            input.Wind();
            Tick(30);
            Require(transport.Command(drive,false)==PlatformCommand.Changed,"Return refused");
            for (int j=0;j<1300 && (input.Winding>0 || drive.Speed>0);j++) Tick(1);
            float parked=drive.Displacement;
            Tick(30);
            Require(parked>0 && parked<5 && drive.Displacement==parked && SetNow()!=null &&
                entities.m_movingBlockEntities.Count==1 && onboard.GetSlotCount(15)==3,"Power loss changed cargo");
            input.Wind(); input.Wind(); input.Wind();
            for (int j=0;j<1600 && SetNow()!=null;j++) Tick(1);
            Require(drive.Dock==0 && SetNow()==null && entities.GetBlockEntity(source)?.Entity==onboard.Entity &&
                onboard.GetSlotCount(15)==3 && onboard.GetSlotValue(15)==PlanksBlock.Index && drops==0,$"Return {kind} dock {drive.Dock}, set {SetNow()?.Position}, chest {entities.GetBlockEntity(source)?.Entity==onboard.Entity}, slot {onboard.GetSlotValue(15)} x{onboard.GetSlotCount(15)}, dropped {drops}, receiver {Total(receiver)} state {drive.State} at {drive.Displacement}");
            Console.WriteLine($"PASS mobile {kind}: chest callbacks, veto, six pitches, midpoint XML, shore drive, {Total(receiver)} unloaded, power loss, return, 0 drops.");
            transport.Dispose();
            project.m_subsystems.Remove(sets);
            project.m_subsystems.Remove(entities);
        }
    }
}
