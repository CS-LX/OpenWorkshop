using Engine;
using Game;
using TemplatesDatabase;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed class MobileTests {
    sealed class Box(int capacity,params (int Value,int Count)[] slots) : ComponentChest {
        public override int SlotsCount => slots.Length;
        public override int GetSlotValue(int i) => slots[i].Count>0 ? slots[i].Value : 0;
        public override int GetSlotCount(int i) => slots[i].Count;
        public override int GetSlotCapacity(int i,int v) => capacity;
        public override int RemoveSlotItems(int i,int n) {
            int taken=Math.Min(slots[i].Count,n);
            slots[i].Count-=taken;
            return taken;
        }
        public override void AddSlotItems(int i,int v,int n) {
            Assert.True(slots[i].Count==0 || slots[i].Value==v);
            Assert.True(n+slots[i].Count<=capacity);
            slots[i]=(v,slots[i].Count+n);
        }
    }

    [Fact] public void GearboxOnlyRecruitsItsOwnTopAndNeverAFactoryBesideIt() {
        var x=Point3.UnitX;
        var y=Point3.UnitY;
        var map=new Dictionary<Point3,int> {
            [default]=WorkshopBlock.Make(Part.Truss),[x]=WorkshopBlock.Make(Part.Carrier),
            [x*2]=WorkshopBlock.Make(Part.Carrier),[x+y]=ChestBlock.Index,[x*2+y]=WorkshopBlock.Make(Part.Drill,1),
            [x*3]=WorkshopBlock.Make(Part.ItemDock,3),[x*3+y]=ChestBlock.Index,[x*2-y]=GraniteBlock.Index
        };
        var rig=new StructureAssembly(p=>map.GetValueOrDefault(p));
        Assert.Equal(PlatformCommand.Ready,rig.Trace(default,out var blocks));
        Assert.Equal(5,blocks.Count);
        Assert.Equal(17,blocks.Sum(b=>StructureAssembly.Mass(b.Value)));
        Assert.Single(blocks,b=>Terrain.ExtractContents(b.Value)==ChestBlock.Index);
        map[x*2+y]=WorkshopBlock.Make(Part.Drive);
        Assert.Equal(PlatformCommand.BadMount,rig.Trace(default,out _));
        map.Remove(x);
        Assert.Equal(PlatformCommand.Ready,rig.Trace(default,out var isolated));
        Assert.Single(isolated);
    }

    [Fact] public void FullReceiverCannotConsumeOrSwapTheSource() {
        var a=new Box(3,(12,1),(5,2));
        var b=new Box(3,(5,3));
        Assert.False(MobileStock.Transfer(a,b));
        Assert.False(MobileStock.Transfer(a,a));
        Assert.Equal(1,a.GetSlotCount(0));
        Assert.Equal(2,a.GetSlotCount(1));
        b.RemoveSlotItems(0,1);
        Assert.True(MobileStock.Transfer(a,b));
        Assert.Equal(1,a.GetSlotCount(0));
        Assert.Equal(1,a.GetSlotCount(1));
        Assert.Equal(3,b.GetSlotCount(0));
    }

    [Fact] public void AShortRunUnloadsProductBeforeTheRestOfTheIngots() {
        var raw=new Box(10,(7,3),(5,6));
        var output=new Box(10,(0,0));
        Assert.True(MobileStock.Transfer(raw,output,v=>v==7));
        Assert.Equal(5,output.GetSlotValue(0));
        Assert.Equal(3,raw.GetSlotCount(0));
        Assert.Equal(5,raw.GetSlotCount(1));
    }

    [Fact] public void RollingMillReservesTheWholeBatchAndCanReuseTheLastInputSlot() {
        static FormingJob? Match(Part k,int v) => k==Part.Breaker && v==8 ? new(12,2,3) : null;
        var a=new Box(4,(8,2),(12,3));
        Assert.False(MobileStock.Mill(a,Match));
        Assert.Equal(2,a.GetSlotCount(0));
        a.RemoveSlotItems(0,1);
        Assert.True(MobileStock.Mill(a,Match));
        Assert.Equal(12,a.GetSlotValue(0));
        Assert.Equal(5,a.GetSlotCount(0)+a.GetSlotCount(1));
        Assert.False(MobileStock.Mill(a,Match));
    }

    [Fact] public void AFullChestOrProtectedRockCannotProduceDrops() {
        var box=new Box(4,(1,4));
        int changes=0;
        var drop=new BlockDropValue { Value=1,Count=1 };
        Assert.False(MobileStock.Harvest([box],drop,()=>++changes>0));
        Assert.Equal(0,changes);
        box.RemoveSlotItems(0,1);
        Assert.False(MobileStock.Harvest([box],drop,()=>false));
        Assert.Equal(3,box.GetSlotCount(0));
        Assert.True(MobileStock.Harvest([box],drop,()=>++changes>0));
        Assert.Equal(1,changes);
        Assert.Equal(4,box.GetSlotCount(0));
    }

    [Fact] public void SoilNeedsTwoClearCellsAndSkipsCrops() {
        var hoe=new Station(Point3.UnitY*2,Part.Tiller,0);
        var target=Point3.UnitZ;
        var map=new Dictionary<Point3,int> { [target]=GrassBlock.Index,[target+Point3.UnitY]=PlanksBlock.Index };
        var work=new MobileWork(null!,null,p=>map.GetValueOrDefault(p),(p,v)=>map[p]=v);
        Assert.False(work.Work(hoe,default,[]));
        map.Remove(target+Point3.UnitY);
        Assert.True(work.Work(hoe,default,[]));
        Assert.Equal(SoilBlock.Index,map[target]);
        Assert.False(work.Work(hoe,default,[]));
        map[target]=DirtBlock.Index;
        map[hoe.Forward]=ChestBlock.Index;
        Assert.False(work.Work(hoe,default,[]));
        Assert.Equal(DirtBlock.Index,map[target]);
    }

    [Fact] public void MovingPitchAndPowerShoeRetainTheirIndependentClocks() {
        var data=new ValuesDictionary();
        WorkshopState.Write(data,[new Station(default,Part.RackDrive,0) { WorkedAt=6, Range=8 },
            new Station(Point3.UnitX,Part.PowerDock,1) { DockCycle=.72f }]);
        var saved=WorkshopState.Read(data).ToArray();
        Assert.Equal(6,saved[0].WorkedAt);
        Assert.Equal(.72f,saved[1].DockCycle);
        Assert.True(saved[1].Accepts(3));
        Assert.False(saved[1].Accepts(1));
        Assert.False(saved[1].Accepts(2));
    }
}
