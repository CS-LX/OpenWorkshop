using Engine;
using Xunit;

namespace OpenWorkshop.Tests;

public sealed class PlatformSafetyTests {
    static readonly BoundingBox Deck = new(Vector3.Zero,new(3,PlatformSafety.DeckHeight,2));

    [Theory]
    [InlineData(-.28f, true)]
    [InlineData(-.34f, false)]
    [InlineData(1.5f, true)]
    [InlineData(3.29f, true)]
    [InlineData(3.34f, false)]
    public void RiderUsesTheSameFootInsetAsTheHost(float x,bool supported) {
        var feet=new Vector3(x,PlatformSafety.DeckHeight,1);
        var body=new BoundingBox(feet-new Vector3(.35f,0,.35f),feet+new Vector3(.35f,1.8f,.35f));
        Assert.Equal(supported,PlatformSafety.Contact(Deck,body,.1f*Vector3.UnitZ)==PlatformContact.Riding);
    }

    [Fact] public void SweptDeckStopsAtASideOrUndersideButNotAtAFlushFace() {
        BoundingBox side=new(new(3.125f,0,1),new(3.8f,2,1.6f));
        BoundingBox below=new(new(1,-1.8f,1),new(2,-.1f,1.7f));
        Assert.Equal(PlatformContact.Clear,PlatformSafety.Contact(Deck,side,new(.125f,0,0)));
        Assert.Equal(PlatformContact.Obstructed,PlatformSafety.Contact(Deck,side,new(.14f,0,0)));
        Assert.Equal(PlatformContact.Obstructed,PlatformSafety.Contact(Deck,below,new(0,-.17f,0)));
        Assert.Equal(PlatformContact.Clear,PlatformSafety.Contact(Deck,below,new(0,.17f,0)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BrakeHoldsOutputWheelWhileInputKeepsTurning(bool lift) {
        var drive=new Station(default,lift ? Part.Hoist : Part.Traverse,0) { Displacement=1.25f };
        List<Pose> parts=[];
        Matrix Wheel() {
            Motion.PoseParts(drive,null,parts);
            return parts.Single(p=>p.Name==(lift ? "WinchDrum" : "RackWheel")).Matrix;
        }
        var stopped=Wheel();
        drive.Turns+=.43f;
        Assert.Equal(stopped,Wheel());
        drive.Displacement+=.23f;
        Assert.NotEqual(stopped,Wheel());
        drive.Displacement=1.25f;
        Assert.Equal(stopped,Wheel());
    }
}
