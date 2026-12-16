using Engine;
using Engine.Graphics;
using Game;
using OpenWorkshop;
using SCIENEW;

// Retrofit the existing two-bay shop. Only the contents of the steel chest change during the shot.
internal sealed partial class FactoryPreview {
    public static void InterlockDemo(string folder, int steel, bool stills) =>
        new FactoryPreview(folder, steel).Commission(stills);

    void Commission(bool stills) {
        Station At(int x,int z) => m_line.At(new(x,0,z))!;
        void Fit(Part kind,int x,int z,int side) {
            var next = new Point3(x,0,z)+Layout.Steps[side];
            var bed = m_line.At(next)!;
            int item = WorkshopBlock.Placement(kind,Layout.Opposite(side),Vector3.UnitZ,
                WorkshopBlock.Make(bed.Kind,bed.Frame),false);
            Put(kind,x,0,z,WorkshopBlock.Face(item));
        }
        // This takeoff only drives the local blower. Its flywheel must coast independently.
        Rod(3,0,5,0);
        Put(Part.Shaft,3,0,6,0);
        Put(Part.Flywheel,3,0,7,0);
        Put(Part.Outlet,3,0,8,0);
        Blower(3,0,9);
        Fit(Part.Fork,4,6,3);
        Fit(Part.Stop,5,3,1);
        Fit(Part.Probe,5,7,1);
        At(5,7).Reversed = true;
        foreach (var (x,y,z) in new[]{(5,0,6),(4,0,5),(4,1,5),(4,1,4),(4,1,3),(4,0,3)})
            Put(y==1 && z==4 ? Part.Pushrod : Part.Cable,x,y,z,0);
        var steelChest = m_outputs[new(6,0,8)];
        var supply = m_inputs[new(6,0,2)];
        var fan = m_blowers[new(3,0,9)];
        var fork = At(4,6);
        var shaft = At(3,6);
        var sensor = At(5,7);
        var gate = At(5,3);
        // The only slot holds a different item. The normal inventory code must refuse the plate.
        steelChest.m_slots[0] = new() { Value=CopperIngotBlock.Index, Count=1 };
        for (int i=0;i<1800 && !At(6,6).Busy;i++) Step(1);
        if (!At(6,6).Busy || !fan.IsWorking() || gate.ControlTarget != At(6,3) ||
            sensor.ControlTarget != At(6,7) || fork.ControlTarget != shaft)
            throw new Exception("Incompatible assembly or no plate at the approach");
        using var photo = new RenderTarget2D(1280,800,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        using var film = new RenderTarget2D(1152,720,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        using var inset = new RenderTarget2D(480,300,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        void Pair(string name) {
            Capture(photo,name+"-line",new(10.3f,9.75f,8.0f),new(5.07f,.49f,5.87f),9.2f,true);
            Capture(photo,name+"-both",new(8.52f,2.2f,9.1f),new(8.45f,.54f,4.8f),-78);
            Capture(photo,name+"-probe",new(7.81f,1.51f,6.96f),new(6.13f,.54f,7.69f),-52);
            Capture(photo,name+"-fork",new(2.06f,1.44f,6.02f),new(3.91f,.48f,6.50f),-48);
            Capture(photo,name+"-stop",new(7.71f,1.73f,4.13f),new(6.13f,.62f,3.52f),-56);
            Capture(photo,name+"-view",new(8.64f,1.87f,7.98f),new(5.14f,.58f,5.31f),-80);
        }
        Pair("open");
        int at = -1, held = 0, right = 0;
        for (int f=0;f<396;f++) {
            if (f==268) {
                if (!shaft.Interlocked || fan.IsWorking() || At(3,7).Speed>0 || !At(6,3).Interlocked ||
                    !At(6,7).Busy || At(6,7).Speed<=0 || supply.GetSlotCount(0)!=held || m_copper<=right ||
                    m_blowers.Values.Count(b=>b.IsWorking())!=4) throw new Exception("Isolated hold failed");
                if (WorkshopWorld.Extract(steelChest)!=CopperIngotBlock.Index) throw new Exception("Chest changed");
                Console.WriteLine($"PASS held from frame {at}, steel intake paused, outfeed powered, copper advanced, four other blowers live");
            }
            Step(2);
            if (shaft.Interlocked && at<0) {
                at=f;
                held=supply.GetSlotCount(0);
                right=m_copper;
                if (held==0 || At(6,3).Interlocked==false) throw new Exception("No upstream hold");
            }
            if (f==128) Pair("held");
            if (f==350) {
                Pair("resumed");
                if (!fan.IsWorking() || shaft.Interlocked || At(6,3).Interlocked || steelChest.GetSlotCount(0)==0)
                    throw new Exception("Failed to release automatically");
            }
            if (stills) continue;
            string name=$"frame-{f:000}";
            if (f is >= 22 and < 70 or >= 251 and < 286) {
                Capture(inset,$"jaw-{f:000}",new(2.06f,1.44f,6.02f),new(3.91f,.48f,6.50f),-48);
                Capture(inset,$"blade-{f:000}",new(7.71f,1.73f,4.13f),new(6.13f,.62f,3.52f),-56);
            }
            if (f<22 || f>=346) Capture(film,name,new(10.3f,9.75f,8.0f),new(5.07f,.49f,5.87f),9.2f,true);
            else if (f<70 || f>=251 && f<286) Capture(film,name,new(7.81f,1.51f,6.96f),new(6.13f,.54f,7.69f),-52);
            else if (f<110 || f>=286 && f<315) Capture(film,name,new(2.06f,1.44f,6.02f),new(3.91f,.48f,6.50f),-48);
            else if (f>=153 && f<251) Capture(film,name,new(8.52f,2.2f,9.1f),new(8.45f, .54f,4.8f),-78);
            else Capture(film,name,new(7.71f,1.73f,4.13f),new(6.13f,.62f,3.52f),-56);
        }
        Display.RenderTarget=null;
        Step(5000);
        if (m_outputs.Values.Any(c=>c.GetSlotCount(0)!=Stock) || m_inputs.Values.Any(c=>c.GetSlotCount(0)!=0) ||
            m_steel!=Stock || m_copper!=Stock || m_line.Stations.Any(s=>s.Busy))
            throw new Exception($"Mismatch after release: {m_steel}, {m_copper}");
        Console.WriteLine($"PASS automatic return, {m_steel} steel and {m_copper} copper plates, all decks cleared");
    }
}
