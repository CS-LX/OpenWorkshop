using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;
using OpenWorkshop;
using SCIENEW;

// Fixed cameras and prescribed crank angles for checking the packaged geometry at both dead centres.
internal static class MotionPreview {
    public static void Run(string output, int steel, int ore) {
        const int w = 840, h = 540;
        using var buffer = new RenderTarget2D(w,h,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        Display.RenderTarget = buffer;
        Display.Viewport = new(0,0,w,h);
        Display.ScissorRectangle = new(0,0,w,h);
        var batch = new PrimitivesRenderer3D();
        var env = new DrawBlockEnvironmentData { Light = 15, Humidity = 8, Temperature = 12 };
        var poses = new List<Pose>();
        var seen = new HashSet<Part>();
        var line = new WorkshopLine(new PonderAssembly());
        Station Put(Part kind,int x,int z,int face = 0) {
            Station part = new(new(x,0,z), kind, face);
            line.Add(part);
            return part;
        }
        void Shoot(string name, Vector3 offset, Vector3 target, float width) {
            Display.Clear(new Color(43,51,55),1,0);
            env.BillboardDirection = -Vector3.Normalize(offset);
            foreach (var s in line.Stations) {
                seen.Add(s.Kind);
                Matrix origin = Matrix.CreateTranslation(new Vector3(s.Position));
                BlocksManager.DrawMeshBlock(batch,WorkshopMeshes.Body(s.Kind,s.Frame),WorkshopMeshes.Skin,
                    Color.White,1,ref origin,env);
                var world = s.Frame.Basis * Matrix.CreateTranslation(new Vector3(s.Position)+new Vector3(.5f,0,.5f));
                WorkshopRenderer.DrawMoving(batch,s,line,world,env,poses);
                if (s.Busy) WorkshopRenderer.DrawItem(batch,s,line,env);
            }
            batch.Flush(Matrix.CreateLookAt(target+offset,target,Vector3.UnitY) *
                Matrix.CreateOrthographic(width,width*h/w,-20,20));
            RenderTarget2D.Save(buffer,Path.Combine(output,name+".png"),ImageFileFormat.Png,true);
        }
        CheckTravel();
        foreach (Part kind in new[]{Part.Roller,Part.Platen,Part.Breaker}) {
            line = new(new PonderAssembly());
            var ram = Put(Part.Ram,0,0,1);
            var bed = Put(kind,1,0);
            bed.TryLoad(kind == Part.Breaker ? ore : steel,0,true);
            line.Advance(0);
            for (int i = 0; i < 24; i++) {
                ram.Turns = bed.Turns = i/24f;
                if (kind == Part.Roller) {
                    bed.Exit = 1;
                    bed.Travel = i <= 12 ? Math.Max(0,Layout.ShuttleTravel*(ram.Extension-.5f)) : .5f;
                    bed.Released = i > 12;
                }
                if (kind == Part.Platen && i == 12) bed.Hits = 1;
                Shoot($"{kind}-{i:00}",new(1.4f,1.5f,6),new(1,.50f,.5f),2.34f);
                if (i%6==0) Shoot($"{kind}-front-{i:00}",new(5,.4f,1),new(.53f,.54f,.5f),1.6f);
            }
        }
        line = new(new PonderAssembly());
        Put(Part.Drive,0,0,1);
        Put(Part.Rod,1,0,1);
        var joint = Put(Part.Shaft,2,0,1);
        Put(Part.Flywheel,3,0,1);
        Put(Part.Outlet,4,0,1);
        var fork = Put(Part.Fork,2,-1);
        Put(Part.Cable,1,-1);
        Put(Part.Pushrod,0,-1,1);
        foreach (var mode in Enum.GetValues<Coupling>()) {
            fork.Pull = 0;
            if (mode == Coupling.Neutral) line.SetCoupling(joint,Coupling.Straight);
            line.SetCoupling(joint,mode);
            line.Advance(0);
            foreach (var s in line.Stations) s.Turns=.19f;
            fork.Pull = mode==Coupling.Neutral ? 1 : 0;
            Shoot($"Drive-{mode}",new(3,4,7),new(2.5f,.42f,.0f),5.9f);
            Shoot($"Fork-{mode}",new(1,3,4),new(2.5f,.49f,.16f),1.91f);
        }
        line = new(new PonderAssembly());
        Put(Part.Feeder,0,0,1);
        var belt = Put(Part.Belt,1,0,1);
        var gate = Put(Part.Junction,2,0,1);
        var probe = Put(Part.Probe,1,-1);
        var stop = Put(Part.Stop,0,-1);
        line.Advance(0);
        belt.TryLoad(steel,1,true);
        for (int i=0;i<=6;i++) {
            belt.Travel = -.12f + .07f*i;
            belt.Released = belt.Travel >= 0;
            probe.Feeler = belt.Travel >= .2f ? 1 : 0;
            probe.Pull=stop.Pull=stop.BladeDrop=i/6f;
            gate.GateAngle = MathF.PI/2*probe.Pull;
            Shoot($"Feed-{i}",new(2,3,5),new(1.5f,.45f,.1f),3.66f);
        }
        Display.RenderTarget = null;
        if(seen.Count!=Enum.GetValues<Part>().Length) throw new Exception("Missing motion case");
        Console.WriteLine($"PASS motion views for {seen.Count} parts, 24 poses per tool and all coupling modes");
    }

    // Use exported vertices, including quantisation. The test follows the actual articulated parts,
    // rather than substituting the nominal lengths from the art script for their endpoints.
    static void CheckTravel() {
        List<Pose> parts = [];
        BoundingBox Bounds(string name) {
            var pose = parts.Single(p=>p.Name==name);
            var vertices = WorkshopMeshes.Get(name).Vertices;
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            for (int i=0;i<vertices.Count;i++) {
                var point = Vector3.Transform(vertices.Array[i].Position,pose.Matrix);
                min = Vector3.Min(min,point);
                max = Vector3.Max(max,point);
            }
            return new(min,max);
        }
        void Require(bool ok,string message,int sample) {
            if (!ok) throw new InvalidDataException($"{message} at sample {sample}");
        }
        var line = new WorkshopLine(new PonderAssembly());
        var head = new Station(default,Part.Ram,0);
        line.Add(head);
        line.Add(new Station(head.Forward,Part.Roller,1));
        line.Advance(0);
        var stop = new Station(default,Part.Stop,0);
        var link = new Station(default,Part.Pushrod,0);
        float overlap = 1, clearance = 1;
        for (int i=0;i<=360;i++) {
            head.Turns=i/360f;
            Motion.PoseParts(head,line,parts);
            var outer=Bounds("ShuttleGuide");
            var sleeve=Bounds("ShuttleSleeve");
            var rod=Bounds("Shuttle");
            overlap=Math.Min(overlap,Math.Min(outer.Max.Z-sleeve.Min.Z,sleeve.Max.Z-rod.Min.Z));
            Require(overlap>.06f,"Cross-feed stage pulled free",i);
            Require(rod.Min.Y>Layout.DeckHeight && rod.Max.Y<Bounds("Slide").Max.Y,
                "Transfer shoe below roller surface or above the crosshead",i);
            Require(Bounds("Link").Min.Y>.04f,"Conrod through sole",i);
            stop.BladeDrop=stop.Pull=link.Pull=i/360f;
            Motion.PoseParts(stop,null,parts);
            var blade=Bounds("Blade");
            var inner=Bounds("StopSleeve");
            var guide=Bounds("StopGuide");
            var gantry=Bounds("Gantry");
            Require(blade.Min.Y>=Layout.DeckHeight && blade.Max.Y>inner.Min.Y &&
                inner.Max.Y>guide.Min.Y && guide.Max.Y>gantry.Min.Y &&
                Math.Max(gantry.Max.Y,Math.Max(blade.Max.Y,Math.Max(inner.Max.Y,guide.Max.Y)))<=1,
                "Stop slide separated or left its working envelope",i);
            Motion.PoseParts(link,null,parts);
            var plunger=Bounds("Plunger");
            Require(plunger.Min.Z>=-.5f && plunger.Min.Z<-.386f && plunger.Max.Z<=.5f &&
                plunger.Max.Z>.386f,"Pushrod escaped a socket",i);
        }
        line.Remove(head.Forward);
        line.Add(new Station(head.Forward,Part.Breaker,1));
        line.Advance(0);
        for(int i=0;i<=360;i++) {
            head.Turns=i/360f;
            Motion.PoseParts(head,line,parts);
            var punch=Bounds("Press");
            float gap=punch.Min.Y-Layout.DeckHeight;
            clearance=Math.Min(clearance,gap);
            Require(gap>.0119f && Math.Abs(punch.Min.Y-(Layout.PunchBottom-Layout.RamTravel*head.Extension))<.0002f,
                "Punch clearance disagrees with stock deformation",i);
        }
        Console.WriteLine($"PASS 361 positions per mechanism, minimum telescoping overlap {overlap:F4}, punch clearance {clearance:F4}");
    }
}
