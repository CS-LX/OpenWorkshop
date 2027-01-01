using Engine;
using Game;
using OpenWorkshop;
using TemplatesDatabase;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed class MobileStructureTests {
    static MovingBlock Cell(int x,int y,int z,Part kind,int face=0) =>
        new() { Offset=new Point3(x,y,z),Value=WorkshopBlock.Make(kind,face) };
    static Matrix Pose(float x,float z,float angle=0) =>
        Matrix.CreateRotationY(angle)*Matrix.CreateTranslation(new Vector3(x,10.5f,z));
    static MobileWork Farm(List<Point3> touched) => new(null!,null,p=>p.Y==9 ? DirtBlock.Index : 0,
        (p,v)=> { Assert.Equal(SoilBlock.Index,v); touched.Add(p); });

    [Fact] public void EachWorkingEndCrossesItsOwnCellsIncludingShortCornerPasses() {
        var rig=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        List<Point3> touched=[];
        var work=Farm(touched);
        rig.Move(Pose(.5f,.49f),Pose(1.5f,1.49f),1,work);
        Assert.Equal(new[]{new Point3(0,9,1),new Point3(1,9,1),new Point3(1,9,2)},touched);
        touched.Clear();
        rig.Move(Pose(1.5f,1.49f),Pose(.5f,.49f),1,work);
        Assert.Equal(new[]{new Point3(1,9,1),new Point3(0,9,1)},touched);
    }

    [Fact] public void ExactDiagonalIsSymmetricWithoutPhantomSideCells() {
        var rig=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        List<Point3> touched=[];
        rig.Move(Pose(.5f,.5f),Pose(-1.5f,-1.5f),1,Farm(touched));
        Assert.Equal(new[]{new Point3(0,9,1),new Point3(-1,9,0),new Point3(-2,9,-1)},touched);
    }

    [Fact] public void OneQuarterTurnWorksTheArcEvenWhenTheChassisDoesNotTranslate() {
        var rig=new MobileRig([Cell(2,1,0,Part.Tiller)]);
        List<Point3> touched=[];
        var work=Farm(touched);
        for (int i=0;i<90;i++) rig.Move(Pose(.5f,.5f,i*MathF.PI/180),Pose(.5f,.5f,(i+1)*MathF.PI/180),.02f,work);
        Assert.Equal(new Point3(2,9,1),touched.First());
        Assert.Equal(new Point3(1,9,-2),touched.Last());
        Assert.True(touched.Count>=5);
        Assert.Equal(touched.Count,touched.Distinct().Count());
    }

    [Fact] public void LoadingALiveToolCannotRepeatTheLastCellOrCatchUpWhileDisengaged() {
        var rig=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        List<Point3> touched=[];
        var work=Farm(touched);
        rig.Move(Pose(.5f,.5f),Pose(.5f,1.2f),1,work);
        var saved=new ValuesDictionary();
        rig.Save(saved);
        var copy=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        copy.Restore(saved);
        copy.Move(Pose(.5f,1.2f),Pose(.5f,1.3f),1,work);
        copy.Enabled=false;
        copy.Move(Pose(.5f,1.3f),Pose(.5f,5.5f),1,work);
        copy.Enabled=true;
        copy.Move(Pose(.5f,5.5f),Pose(.5f,6.5f),1,work);
        Assert.Equal(new[]{1,2,7},touched.Select(p=>p.Z));
    }

    [Fact] public void StationaryToolsRequirePowerAndPreserveTheClock() {
        var rig=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        List<Point3> touched=[];
        var work=Farm(touched);
        rig.Idle(Pose(.5f,.5f),2,work);
        rig.StationaryPower=true;
        rig.Idle(Pose(.5f,.5f),.75f,work);
        var data=new ValuesDictionary();
        rig.Save(data);
        var copy=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        copy.Restore(data);
        Assert.Empty(touched);
        copy.Idle(Pose(.5f,.5f),.25f,work);
        Assert.Single(touched);
    }

    [Fact] public void TiltedTillerCannotWorkThroughAnOverheadPlatform() {
        var rig=new MobileRig([Cell(0,1,0,Part.Tiller)]);
        List<Point3> touched=[];
        rig.Move(Pose(.5f,.5f),Matrix.CreateRotationX(.3f)*Pose(.5f,2.5f),1,Farm(touched));
        Assert.Empty(touched);
        Assert.False(rig.Parts[0].ToolReach);
    }

    [Fact] public void PivotCarriesARealChestAndRestoresSlotsAndToolPhase() {
        var at=new Point3(1,1,0);
        var load=new SwingLoad([Cell(0,0,0,Part.Truss),Cell(1,0,0,Part.Carrier),
            new MovingBlock { Offset=at,Value=ChestBlock.Index },Cell(2,0,0,Part.Carrier),Cell(2,1,0,Part.Mill)],false);
        load.Rig.Attach(at,new ComponentChest { m_slots=[new(),new() { Value=IronBlock.Index,Count=17 }] });
        load.Rig.Pose(.35f);
        var data=new ValuesDictionary();
        load.Save(data,.5f);
        var station=new Station(default,Part.Turntable,0) { Range=1 };
        SwingLoad.Restore(data,station);
        var rig=station.Swing!.Rig;
        Assert.Equal(17,rig.ChestAt(at)!.GetSlotCount(1));
        Assert.Equal(IronBlock.Index,rig.ChestAt(at)!.GetSlotValue(1));
        Assert.Equal(.35f,rig.Parts.Last().Turns);
        Assert.Equal(.5f,station.Displacement);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ChestAndToolDirectionsRoundTripFromEveryHeading(int face) {
        var box=new MovingBlock { Offset=new(1,1,0),Value=Terrain.MakeBlockValue(ChestBlock.Index,0,3) };
        var cells=new[]{Cell(0,0,0,Part.Truss),Cell(0,1,0,Part.Helm,face),Cell(1,0,0,Part.Carrier),box,
            Cell(2,0,0,Part.Carrier),Cell(2,1,0,Part.Grab,2)};
        var grid=new VehicleGrid(cells,face);
        var rebuilt=grid.Land(face).ToDictionary(c=>c.Offset,c=>c.Value);
        foreach (var b in cells) Assert.Equal(b.Value,rebuilt[b.Offset]);
        Assert.Equal(3,grid.Rig.Parts.Count);
    }

    [Fact] public void ParkedBoatKeepsItsDraftAfterReload() {
        var grid=new VehicleGrid([Cell(0,0,0,Part.Truss),Cell(0,1,0,Part.Helm)],0);
        var body=new VehicleBody(grid,new(1.1f,3.8f,2.5f),.36f,-1) { Displaced=4.5f };
        var copy=VehicleBody.Load(body.Save());
        Assert.True(copy.Parked);
        Assert.Equal(body.Displaced,copy.Displaced);
        Assert.Equal(body.Origin,copy.Origin);
        Assert.Equal(body.Yaw,copy.Yaw);
    }
}
