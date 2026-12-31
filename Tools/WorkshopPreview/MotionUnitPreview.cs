using System.Xml.Linq;
using Engine;
using Game;
using OpenWorkshop;
using TemplatesDatabase;

internal static partial class PlatformPreview {
    static void CheckUnits(Func<ValuesDictionary,SubsystemMovingBlocks> load,Func<Point3,int?> read,
        Action<Point3,int> place,Action<WorkshopLine,IMovingBlockSet,string> photo) {
        int layer=25;
        foreach (var kind in new[]{Part.Turntable,Part.Hinge,Part.RackDrive,Part.Winch,Part.Piston}) {
            var data=new ValuesDictionary();
            data.SetValue("MovingBlockSets",new ValuesDictionary());
            var sets=load(data);
            var line=new WorkshopLine(new PonderAssembly());
            int dropped=0;
            layer+=20; // Keep the twelve-block drop clear of the previous test's parked load.
            var drive=new Station(new(7,layer,6),kind,0);
            var motor=new Station(drive.Position-Point3.UnitX,Part.Drive,1);
            line.Add(drive);
            line.Add(motor);
            motor.Wind(); motor.Wind(); motor.Wind();
            void Build(Point3 at,Part k) {
                place(at,WorkshopBlock.Make(k));
                if (line.At(at)==null) line.Add(new Station(at,k,0));
            }
            Build(drive.Position,kind);
            Build(motor.Position,Part.Drive);
            var root=drive.Anchor;
            var cells=new Dictionary<Point3,int>();
            void Add(Point3 p,int v) {
                cells[p]=v;
                place(p,v);
            }
            Add(root,WorkshopBlock.Make(Part.Truss));
            PlatformTransport Bind()=>new(line,sets,read,place,(_,_)=>dropped++);
            var rig=Bind();
            void Tick(int n) {
                for (int i=0;i<n;i++) {
                    line.Advance(WorkshopLine.Step);
                    rig.Update();
                    sets.Update(WorkshopLine.Step);
                    rig.SyncPoses();
                }
            }
            void RunTo(float d) {
                for (int i=0;i<2200 && drive.PlatformAttached && drive.Displacement<d;i++) {
                    if (i>0 && i%600==0) motor.Wind();
                    Tick(1);
                }
                Require(drive.Displacement>=d,$"{kind}: stopped at {drive.Displacement} / {d}, {drive.State}");
            }
            void Shot(string suffix) => photo(line,sets.FindMovingBlocks(PlatformTransport.Id,drive.Position)!,
                $"Unit-{kind}-{suffix}");
            Tick(45);
            var axis=Point3.UnitX;
            if (kind.IsPivot()) {
                Add(root+axis,WorkshopBlock.Make(Part.Truss));
                int clamp=WorkshopBlock.Placement(Part.Latch,1,Vector3.UnitZ,WorkshopBlock.Make(Part.Truss),false);
                Add(root+axis*2,Terrain.ReplaceData(clamp,Terrain.ExtractData(clamp)|WorkshopBlock.LockBit));
                Add(root+axis*3,Terrain.MakeBlockValue(OakWoodBlock.Index,0,2));
                var diagonal=root+axis*2+(kind==Part.Turntable ? -Point3.UnitZ : Point3.UnitY)*2;
                place(diagonal,GraniteBlock.Index);
                Require(rig.Command(drive,false)==PlatformCommand.Blocked &&
                    cells.All(e=>read(e.Key)==e.Value),kind+" missed a mid-arc obstacle");
                place(diagonal,0);
                Require(rig.Command(drive,true)==PlatformCommand.Angle && drive.Range==2,kind+" angle limit");
                for (int i=1;i<kind.MaxRange();i++) rig.Command(drive,true);
            } else if (kind==Part.RackDrive) {
                Require(rig.Command(drive,false)==PlatformCommand.NeedRack,"No rails under trolley");
                for (int i=1;i<=10;i++) Build(drive.Position+drive.Rail*i,i==9 ? Part.EndStop : Part.Rack);
                Require(rig.Command(drive,true)==PlatformCommand.Range && drive.Range==9,"Ignored physical stop");
            } else if (kind==Part.Winch) {
                Require(rig.Command(drive,false)==PlatformCommand.NeedPulley,"Lifted without sheave");
                Build(drive.Forward,Part.Pulley);
                place(drive.Forward,WorkshopBlock.Make(Part.Pulley,2));
                Require(rig.Command(drive,false)==PlatformCommand.NeedPulley,"Accepted backwards sheave");
                place(drive.Forward,WorkshopBlock.Make(Part.Pulley));
                for (int i=0;i<3;i++) rig.Command(drive,true);
            } else {
                for (int i=0;i<4;i++) rig.Command(drive,true);
                Require(drive.Range==6,"Six-block ram stroke");
            }
            var range=drive.Range;
            var result=rig.Command(drive,false);
            Require(result==PlatformCommand.Changed,$"{kind} launch {result}");
            Require(rig.Command(drive,true)==PlatformCommand.Home,"Changed a moving limit");
            RunTo(.21f*range);
            Shot("start");
            if (kind.IsPivot()) {
                var collisions=new DynamicArray<ComponentBody.CollisionBox>();
                var center=SwingLoad.Center(drive);
                rig.QuerySwing(new(center-new Vector3(.1f),center+new Vector3(.1f)),collisions);
                Require(collisions.Count>0,"Missing swing collider");
                float t=drive.Displacement;
                drive.Speed=0;
                rig.Update();
                Require(drive.Displacement==t,"Unpowered pivot drift");
                rig.Command(drive,false);
                Tick(5);
                Require(drive.Displacement<t,"Mid-turn reverse failed");
                rig.Command(drive,false);
            }
            if (kind is Part.RackDrive or Part.Winch) {
                var guide=kind==Part.Winch ? drive.Forward : drive.Position+drive.Rail*5;
                var part=read(guide)!.Value;
                place(guide,0);
                float t=drive.Displacement;
                Tick(12);
                Require(drive.Displacement==t && drive.State==Condition.Held,kind+" kept moving after guide removal");
                place(guide,part);
            }
            RunTo(.48f*range);
            Shot("half");
            var before=drive.Displacement;
            var saved=new ValuesDictionary();
            sets.Save(saved);
            WorkshopState.Write(saved,line.Stations);
            var xml=new XElement("Values");
            saved.Save(xml);
            var restored=new ValuesDictionary();
            restored.ApplyOverrides(XElement.Parse(xml.ToString()));
            rig.Dispose();
            sets=load(restored);
            line=new WorkshopLine(new PonderAssembly());
            foreach (var part in WorkshopState.Read(restored)) line.Add(part);
            drive=line.At(drive.Position)!;
            motor=line.At(motor.Position)!;
            rig=Bind();
            if (!kind.IsPivot()) {
                if (kind==Part.Winch) Build(drive.Forward,Part.Pulley);
                if (kind==Part.RackDrive)
                    for (int i=1;i<=10;i++) Build(drive.Position+drive.Rail*i,i==9 ? Part.EndStop : Part.Rack);
            }
            rig.Update(0);
            Require(Math.Abs(drive.Displacement-before)<.0001f && drive.Range==range,kind+" lost pose on reload");
            RunTo(.76f*range);
            Shot("near");
            RunTo(range);
            Require(!drive.PlatformAttached && drive.Dock==range,kind+" failed docking");
            if (kind.IsPivot()) {
                var axisEnd=kind==Part.Turntable ? -Point3.UnitZ : Point3.UnitY;
                var lockAt=read(root+axisEnd*2)!.Value;
                Require(WorkshopBlock.Locked(lockAt) && Layout.Steps[WorkshopBlock.Frame(lockAt).Up]==axisEnd,
                    kind+" lock did not rotate with cargo");
                var log=read(root+axisEnd*3)!.Value;
                Require(Terrain.ExtractContents(log)==OakWoodBlock.Index &&
                    WoodBlock.GetCutFace(Terrain.ExtractData(log))==(kind==Part.Turntable ? 0 : 4),
                    kind+" lost log orientation");
            }
            motor.Wind(); motor.Wind();
            Tick(10);
            Require(rig.Command(drive,false)==PlatformCommand.Changed,kind+" failed return");
            for (int i=0;i<2200 && drive.PlatformAttached;i++) Tick(1);
            Require(drive.Dock==0 && !drive.PlatformAttached && dropped==0 && cells.All(kv=>read(kv.Key)==kv.Value),
                kind+" return lost member, lock or log orientation");
            if (kind==Part.RackDrive) {
                for (int k=9;k<=25;k++) {
                    var p=drive.Position+drive.Rail*k;
                    place(p,WorkshopBlock.Make(Part.Rack));
                }
                Require(rig.Command(drive,true)==PlatformCommand.Range && drive.Range==24,"24 cell track limit");
            } else {
                while (drive.Range<kind.MaxRange())
                    Require(rig.Command(drive,true) is PlatformCommand.Range or PlatformCommand.Angle,"Limit adjustment failed");
            }
            int limit=kind.MaxRange();
            motor.Wind(); motor.Wind(); motor.Wind();
            Tick(15);
            if (kind==Part.Winch) {
                var blocked=root+drive.Rail*limit;
                place(blocked,GraniteBlock.Index);
                Require(rig.Command(drive,false)==PlatformCommand.Blocked && read(root)==cells[root],"Unsafe winch landing");
                place(blocked,0);
            }
            var full=rig.Command(drive,false);
            Require(full==PlatformCommand.Changed,kind+" failed full extension: "+full);
            if (kind.IsPivot()) {
                RunTo(.19f);
                var obstruction=root+Point3.UnitX*2+(kind==Part.Turntable ? -Point3.UnitZ : Point3.UnitY)*2;
                place(obstruction,GraniteBlock.Index);
                Tick(100);
                float brake=drive.Displacement;
                Require(brake<.5f && drive.State==Condition.Held && drive.PlatformAttached,"Entered a late obstruction");
                Tick(4);
                Require(brake==drive.Displacement,"Failed to hold angle");
                place(obstruction,0);
            }
            if (kind==Part.RackDrive) {
                // A fully wound hand drive runs out before the 24th cell.
                for (int n=0;n<1600 && (motor.Winding>0 || drive.Speed>0);n++) Tick(1);
                float stop=drive.Displacement;
                Tick(30);
                Require(stop>10 && stop<24 && drive.PlatformAttached && stop==drive.Displacement,
                    "Long rack drifted or lost the frame after running out of power");
                motor.Wind(); motor.Wind(); motor.Wind();
                Console.WriteLine($"PASS rack held at {stop:F3} cells across the chunk boundary, resuming under power.");
            }
            RunTo(limit);
            Require(drive.Dock==limit && !drive.PlatformAttached && dropped==0,kind+" missed full limit");
            motor.Wind(); motor.Wind(); motor.Wind();
            Tick(10);
            Require(rig.Command(drive,false)==PlatformCommand.Changed,kind+" failed maximum return");
            for (int k=0;k<3000 && drive.PlatformAttached;k++) {
                if (k%300==0) motor.Wind();
                Tick(1);
            }
            Require(drive.Dock==0 && !drive.PlatformAttached && dropped==0 && cells.All(kv=>read(kv.Key)==kv.Value),
                kind+" maximum return lost member or lock");
            rig.Dispose();
            Console.WriteLine($"PASS {kind} max {(kind.IsPivot()?limit*90+" degrees":limit+" cells")}, full travel and return.");
            Console.WriteLine($"PASS {kind} limit {range}{(kind.IsPivot() ? " quarter-turn" : " cells")}, midpoint XML and exact return.");
        }
    }
}
