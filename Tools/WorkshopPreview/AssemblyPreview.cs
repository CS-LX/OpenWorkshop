using System.Xml.Linq;
using Engine;
using Game;
using OpenWorkshop;
using TemplatesDatabase;

internal static partial class PlatformPreview {
    static void CheckFrame(Part kind,Func<ValuesDictionary,SubsystemMovingBlocks> load,
        Func<Point3,int?> read,Action<Point3,int> place,Action<WorkshopLine,IMovingBlockSet,string> photo) {
        var data=new ValuesDictionary();
        data.SetValue("MovingBlockSets",new ValuesDictionary());
        var sets=load(data);
        var line=new WorkshopLine(new PonderAssembly());
        var drive=new Station(new(7,10,6),kind,0);
        var motor=new Station(new(6,10,6),Part.Drive,0);
        var origin=drive.Forward;
        line.Add(drive);
        line.Add(motor);
        motor.Wind(); motor.Wind(); motor.Wind();
        int dropped=0;
        Point3? protectedCargo=null;
        void Change(Point3 p,int value) {
            if (p!=protectedCargo || value!=0) place(p,value);
        }
        PlatformTransport Bind()=>new(line,sets,read,Change,(_,_)=>dropped++);
        var transport=Bind();
        var shape=new Dictionary<Point3,int>();
        void Add(Point3 p,int value) {
            shape.Add(p,value);
            place(p,value);
        }
        int frame=WorkshopBlock.Make(Part.Truss);
        Add(origin,frame);
        var clamps=new List<Station>();
        foreach (int x in new[]{-1,1}) {
            var post=origin+Point3.UnitX*x;
            Add(post,frame);
            Add(post+Point3.UnitY,frame);
            var bolt=new Station(post+Point3.UnitY*2,Part.Latch,0);
            clamps.Add(bolt);
            Add(bolt.Position,WorkshopBlock.Make(Part.Latch));
            Add(bolt.Position+Point3.UnitY,Terrain.MakeBlockValue(x<0?PlanksBlock.Index:GraniteBlock.Index,0,x<0?9:0));
            Require(transport.UseSpanner(bolt,out _,out _,out _)==PlatformCommand.Locked,"Wrench failed to lock");
            shape[bolt.Position]=read(bolt.Position)!.Value;
        }
        // An unrelated column lies inside the traverse envelope, in the centre of the U.
        var hole=origin+Point3.UnitY+Point3.UnitZ;
        if (kind==Part.Traverse) place(hole,StoneBrickBlock.Index);
        void Step(int count) {
            for (int i=0;i<count;i++) {
                line.Advance(WorkshopLine.Step);
                transport.Update();
                sets.Update(WorkshopLine.Step);
                transport.SyncPoses();
            }
        }
        Step(45);
        Require(transport.UseSpanner(drive,out int count,out int mass,out _)==PlatformCommand.Ready && count==9 && mass==19,
            $"Bad frame count/weight {count}/{mass}");
        protectedCargo=clamps[0].Position+Point3.UnitY;
        Require(transport.Command(drive,false)==PlatformCommand.Blocked && !drive.PlatformAttached &&
            sets.FindMovingBlocks(PlatformTransport.Id,drive.Position)==null &&
            shape.All(kv=>read(kv.Key)==kv.Value) && dropped==0,"Veto lost paint or duplicated a framed load");
        protectedCargo=null;
        Require(transport.Command(drive,false)==PlatformCommand.Changed,"Frame refused departure");
        Require(shape.Keys.All(p=>read(p)==0),"Frame duplicate at departure");
        IMovingBlockSet Active()=>sets.FindMovingBlocks(PlatformTransport.Id,drive.Position) ??
            throw new Exception($"{kind} lost framed load at {drive.Displacement}");
        void Until(float distance) {
            for (int i=0;i<900 && drive.PlatformAttached && drive.Displacement<distance;i++) Step(1);
            Require(drive.Displacement>=distance,$"Load stalled at {drive.Displacement}");
        }
        Until(.38f);
        photo(line,Active(),kind+"-frame-low");
        Require(transport.UseSpanner(drive,out int movingCount,out int movingMass,out _)==PlatformCommand.Ready &&
            movingCount==count && movingMass==mass,"Moving weight changed");
        var before=Active().Position;
        var saved=new ValuesDictionary();
        sets.Save(saved);
        WorkshopState.Write(saved,line.Stations);
        var node=new XElement("Values");
        saved.Save(node);
        var restored=new ValuesDictionary();
        restored.ApplyOverrides(XElement.Parse(node.ToString()));
        transport.Dispose();
        sets=load(restored);
        line=new WorkshopLine(new PonderAssembly());
        foreach (var item in WorkshopState.Read(restored)) line.Add(item);
        drive=line.At(drive.Position)!;
        motor=line.At(motor.Position)!;
        transport=Bind();
        Require(Active().Position==before && Active().Blocks.Count==9,"Save changed frame");
        Step(1); // First simulation tick rebinds the host set to the loaded drive.
        Until(1.74f);
        Require(drive.StructureMass==mass,"Lost mass after save");
        photo(line,Active(),kind+"-frame-high");
        Until(2);
        var shift=drive.Rail*2;
        Require(!drive.PlatformAttached && shape.All(kv=>read(kv.Key+shift)==kv.Value),"Lost shape, lock, or paint at landing");
        var release=new Station(clamps[0].Position+shift,Part.Latch,0);
        var payload=release.Position+Point3.UnitY;
        var wood=read(payload);
        Require(transport.UseSpanner(release,out _,out _,out _)==PlatformCommand.Released,"Cannot release landed block");
        Require(transport.UseSpanner(drive,out count,out int lighter,out _)==PlatformCommand.Ready && count==8 && lighter==17,
            "Unlocked cargo still contributes mass");
        motor.Wind(); motor.Wind();
        Require(transport.Command(drive,false)==PlatformCommand.Changed,"Cannot return empty clamp");
        for (int i=0;i<900 && drive.PlatformAttached;i++) Step(1);
        Require(drive.Dock==0 && !drive.PlatformAttached && dropped==0 && read(payload)==wood &&
            read(payload-shift)==0 && read(clamps[1].Position+Point3.UnitY)==GraniteBlock.Index &&
            !WorkshopBlock.Locked(read(clamps[0].Position)!.Value) && WorkshopBlock.Locked(read(clamps[1].Position)!.Value),
            "Release moved the wrong cargo");
        if (kind==Part.Traverse) Require(read(hole)==StoneBrickBlock.Index,"Frame hole swept a neighbouring wall");
        transport.Dispose();
        Console.WriteLine($"PASS {kind} U-frame, protected cargo rollback, 9 parts mass {mass}, lock and paint XML, release one, 8 return mass {lighter}, no loss.");
    }
}
