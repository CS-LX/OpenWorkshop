using Engine;
using Game;
using OpenWorkshop;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed class VehicleTests {
    static MovingBlock Cell(int x,int y,int z,Part kind,int face=0) =>
        new() { Offset=new Point3(x,y,z), Value=WorkshopBlock.Make(kind,face) };

    static List<MovingBlock> Rig(Part running) {
        var cells=new List<MovingBlock> { Cell(0,0,-1,Part.Truss),Cell(0,0,0,Part.Truss),Cell(0,0,1,Part.Truss),
            Cell(0,1,0,Part.Helm),Cell(0,1,-1,Part.Motor) };
        foreach (int x in new[]{-1,1}) {
            cells.Add(Cell(x,0,-1,running));
            cells.Add(Cell(x,0,1,running==Part.Wheel ? Part.Steering : running));
        }
        if (running!=Part.Wheel) cells.Add(Cell(0,0,-2,Part.Propeller));
        return cells;
    }

    static VehicleBody Make(Part kind) => new(new VehicleGrid(Rig(kind),0),new(.5f,10.5f,.5f),0,3);
    static int? Land(Point3 p) => p.Y<10 ? GraniteBlock.Index : 0;
    static int? Lake(Point3 p) => p.Y<10 ? WaterBlock.Index : 0;
    static void Run(VehicleBody v,int count,PilotInput input,Func<Point3,int?> read) {
        v.Command(input);
        for (int i=0;i<count;i++) {
            var old=v.Origin;
            float yaw=v.Yaw;
            (v.Origin,v.Yaw)=v.Predict(input,read);
            v.Animate(old,yaw);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AxleEndsFollowTheActualFrameOnEitherHand(int face) {
        var parts=new List<Pose>();
        var line=new WorkshopLine(new PonderAssembly());
        var p=new Point3(13,7,-6);
        var right=Layout.Steps[(face+1)&3];
        var wheel=new Station(p,Part.Steering,face) { Steer=-.46f,Turns=.38f };
        line.Add(wheel);
        void Check(params int[] expected) {
            Motion.PoseParts(wheel,line,parts);
            Assert.Single(parts,p=>p.Name=="RoadTire");
            foreach (string name in new[]{"SteerMount","KingPin"}) {
                var sides=parts.Where(part=>part.Name==name)
                    .Select(part=>Math.Sign(part.Matrix.Right.X)).Order().ToArray();
                Assert.Equal(expected,sides);
            }
        }
        Check();
        line.Add(new(p-right,Part.Truss,0));
        Check(-1);
        line.Add(new(p+right,Part.Truss,0));
        Check(-1,1);
        line.Remove(p-right);
        Check(1);
        line.Remove(p+right);
        line.Add(new(p+Point3.UnitY,Part.Truss,0));
        Check(1);
        Assert.True(Assert.Single(parts,p=>p.Name=="ReturnArm").Matrix.M32>.99f);
    }

    [Fact]
    public void CabinAndFloatsHaveNoConveyorRollersAndTheSteeringMarkFollowsTheWheel() {
        var parts=new List<Pose>();
        var line=new WorkshopLine(new PonderAssembly());
        Motion.PoseParts(new(default,Part.Helm,0),line,parts);
        Assert.Empty(parts);
        Motion.PoseParts(new(default,Part.Pontoon,0),line,parts);
        Assert.Empty(parts);
        Motion.PoseParts(new(default,Part.Steering,0) { Steer=.46f,Turns=.31f },line,parts);
        Assert.Equal(parts.Single(p=>p.Name=="RoadTire").Matrix,parts.Single(p=>p.Name=="SteerRing").Matrix);
    }

    [Fact]
    public void MovingVehicleCannotPickUpAnAxleFromTheSurroundingWorld() {
        var grid=new VehicleGrid(Rig(Part.Wheel),0);
        var line=new WorkshopLine(new PonderAssembly());
        var parts=new List<Pose>();
        foreach (var wheel in grid.Modules.Where(m=>m.Kind is Part.Wheel or Part.Steering)) {
            var outside=wheel.Position.X*Point3.UnitX;
            line.Add(new(wheel.Position+outside,Part.Truss,0));
            Motion.PoseParts(wheel,line,parts,vehicle:grid);
            var mount=Assert.Single(parts,p=>p.Name is "SteerMount" or "DriveMount");
            Assert.Equal(-wheel.Position.X,Math.Sign(mount.Matrix.Right.X));
            Assert.Single(parts,p=>p.Name=="KingPin");
            Assert.DoesNotContain(parts,p=>p.Name=="ReturnArm");
        }
    }

    [Fact]
    public void MotorAndRunningGearAreRequiredBeforeTakingTerrain() {
        var cells=Rig(Part.Wheel);
        Assert.Equal(PlatformCommand.Ready,new VehicleGrid(cells,0).Validate());
        cells[5]=Cell(-1,0,-1,Part.Wheel,1);
        Assert.Equal(PlatformCommand.AlignWheel,new VehicleGrid(cells,0).Validate());
        cells.RemoveRange(5,4);
        Assert.Equal(PlatformCommand.NeedRunningGear,new VehicleGrid(cells,0).Validate());
        cells.RemoveAt(4);
        Assert.Equal(PlatformCommand.NeedMotor,new VehicleGrid(cells,0).Validate());
        cells.RemoveAt(3);
        Assert.Equal(PlatformCommand.NeedHelm,new VehicleGrid(cells,0).Validate());
    }

    [Fact]
    public void CanonicalGridAndFittingsSurviveFourHeadings() {
        var grid=Make(Part.LiftFan).Grid;
        for (int face=0;face<4;face++) {
            var local=new VehicleGrid(grid.Land(face),face);
            Assert.Equal(PlatformCommand.Ready,local.Validate());
            foreach (var (p,value) in grid.Cells) Assert.Equal(value,local.At(p));
            Assert.Equal(0,local.At(new(3,0,0)));
        }
    }

    [Fact]
    public void PayloadMovesCentreAndRaisesInertiaWithoutChangingFrameCoordinates() {
        var rig=Rig(Part.Wheel);
        var empty=new VehicleGrid(rig,0);
        Assert.Equal(20,empty.Mass);
        Assert.Equal(0,empty.Center.X);
        rig.Add(new MovingBlock { Offset=new(2,1,1),Value=IronBlock.Index });
        var grid=new VehicleGrid(rig,0);
        Assert.Equal(16f/28,grid.Center.X,4);
        Assert.True(grid.YawInertia>empty.YawInertia+20);
        var v=new VehicleBody(grid,new(5.5f,20.5f,2.5f),.78f,7);
        foreach (var (p,_) in grid.Cells)
            Assert.True(Vector3.Distance(v.Local(v.World(p)),new Vector3(p))<.0001f);
    }

    [Fact]
    public void GroundContactDrivesAndSteeringReversesWithMotion() {
        var forward=Make(Part.Wheel);
        var reverse=Make(Part.Wheel);
        var airborne=Make(Part.Wheel);
        Run(forward,74,new(1,1),Land);
        Run(reverse,74,new(-1,1),Land);
        Run(airborne,74,new(1,1),_=>0);
        Assert.True(forward.Yaw>.2f && reverse.Yaw<-.2f);
        Assert.True(forward.Origin.Z>2 && reverse.Origin.Z<0);
        Assert.Equal(0,airborne.Velocity.Z);
        Assert.Equal(0,airborne.Yaw);
        Assert.True(airborne.Origin.Y<8);
        Assert.NotEqual(forward.Grid.Modules.Find(m=>m.Position==new Point3(-1,0,1))!.Turns,
            forward.Grid.Modules.Find(m=>m.Position==new Point3(1,0,1))!.Turns);
        Run(forward,90,new(1,1,Park:true),Land);
        Assert.True(forward.Velocity.Length()<.02f && Math.Abs(forward.Spin)<.02f);
    }

    [Fact]
    public void DisplacedWaterBalancesMassAndThrustRequiresImmersion() {
        var v=Make(Part.Pontoon);
        Assert.Equal(PlatformCommand.Ready,v.Grid.Validate());
        Run(v,360,default,Lake);
        Assert.Equal(v.Grid.Mass,v.Displaced,2);
        Assert.Equal(10.5f-v.Grid.Mass/(VehicleBody.FloatCapacity*4),v.Origin.Y,3);
        Run(v,90,new(1,.4f),Lake);
        Assert.True(v.Origin.Z>2 && v.Yaw>0);
        var dry=Make(Part.Pontoon);
        Run(dry,90,new(1,1),Land);
        Assert.Equal(.5f,dry.Origin.Z);
        Assert.Equal(0,dry.Yaw);
    }

    [Fact]
    public void LiftIsLimitedAndAltitudeHoldsWhileTurning() {
        var v=Make(Part.LiftFan);
        Assert.Equal(PlatformCommand.Ready,v.Grid.Validate());
        Run(v,200,new(0,.2f,1),Land);
        Assert.Equal(11.5f,v.Origin.Y,2);
        Assert.True(v.Yaw>.2f);
        Run(v,200,new(0,0,-1),Land);
        Assert.Equal(10.5f,v.Origin.Y,2);
        for (int i=0;i<20;i++) v.Command(new(0,0,1));
        Assert.Equal(v.Elevation+12,v.Target);
        foreach (var kind in new[]{Part.Pontoon,Part.LiftFan}) {
            var heavy=Rig(kind);
            heavy.Add(new MovingBlock { Offset=new(1,1,0),Value=IronBlock.Index });
            heavy.Add(new MovingBlock { Offset=new(-1,1,0),Value=IronBlock.Index });
            Assert.Equal(PlatformCommand.Heavy,new VehicleGrid(heavy,0).Validate());
        }
    }

    [Fact]
    public void SavePreservesMomentumHeadingAndPerWheelRotation() {
        var v=Make(Part.Wheel);
        Run(v,70,new(.8f,-.5f),Land);
        var restored=VehicleBody.Load(v.Save());
        Assert.Equal(v.Driver,restored.Driver);
        Assert.Equal(v.Grid.Modules.Select(m=>m.Turns),restored.Grid.Modules.Select(m=>m.Turns));
        Run(v,30,default,Land);
        Run(restored,30,default,Land);
        Assert.Equal(v.Origin,restored.Origin);
        Assert.Equal(v.Yaw,restored.Yaw);
        Assert.Equal(v.Velocity,restored.Velocity);
    }

    [Fact]
    public void HostLocomotionBecomesOnePilotCommandWithoutEatingLookOrInventory() {
        var input=new PlayerInput { Move=new(-1,0,.75f),Look=new(.1f,.3f),ToggleInventory=true,
            Jump=true,Interact=new Ray3(Vector3.Zero,Vector3.UnitZ) };
        Assert.Equal(new PilotInput(.75f,1,1,true),PilotInput.Read(ref input));
        Assert.True(input.ToggleInventory);
        Assert.Equal(new Vector2(.1f,.3f),input.Look);
        Assert.False(input.Jump);
        Assert.Null(input.Interact);
        Assert.Equal(Vector3.Zero,input.Move);
    }
}
