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
        Dictionary<Point3,int>? surroundings=null;
        VehicleBody? vehicle=null;
        void Shoot(string name, Vector3 offset, Vector3 target, float width, IMovingBlockSet? platform = null,
            ComponentBody? passenger = null, Point3? obstacle = null) {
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
            if (platform != null) foreach (var block in platform.Blocks) {
                var position=platform.Position+new Vector3(block.Offset);
                int id=Terrain.ExtractContents(block.Value);
                if (id==WorkshopBlock.Index) {
                    Part kind=WorkshopBlock.Kind(block.Value);
                    seen.Add(kind);
                    Matrix loc=Matrix.CreateTranslation(position);
                    BlocksManager.DrawMeshBlock(batch,WorkshopMeshes.Body(kind,WorkshopBlock.Frame(block.Value),WorkshopBlock.Locked(block.Value)),
                        WorkshopMeshes.Skin,Color.White,1,ref loc,env);
                } else {
                    var loc=Matrix.CreateTranslation(position+new Vector3(.5f));
                    BlocksManager.Blocks[id].DrawBlock(batch,block.Value,Color.White,1,ref loc,env);
                }
            }
            if (surroundings!=null) foreach (var (p,v) in surroundings) {
                if (VehicleBody.Water(v)) {
                    var a=new Vector3(p)+Vector3.UnitY;
                    var b=a+Vector3.UnitX;
                    var c=b+Vector3.UnitZ;
                    var d=a+Vector3.UnitZ;
                    var blue=new Color(22,61,78,137);
                    var water=batch.FlatBatch(1,DepthStencilState.DepthRead,RasterizerState.CullNoneScissor,BlendState.AlphaBlend);
                    water.QueueQuad(a,b,c,d,blue);
                    water.QueueLine(a,b,new Color(48,86,95,90));
                    continue;
                }
                var matrix=Matrix.CreateTranslation(new Vector3(p)+new Vector3(.5f));
                BlocksManager.Blocks[Terrain.ExtractContents(v)].DrawBlock(batch,v,Color.White,1,ref matrix,env);
            }
            if (vehicle!=null) {
                foreach (var s in vehicle.Grid.Modules) seen.Add(s.Kind);
                WorkshopRenderer.DrawVehicle(batch,vehicle,line,env,poses);
            }
            if (passenger!=null) {
                DrawProbe(batch.FlatBatch(),passenger);
                if (obstacle is Point3 cell) {
                    Matrix location=Matrix.CreateTranslation(new Vector3(cell)+new Vector3(.5f));
                    BlocksManager.Blocks[GraniteBlock.Index].DrawBlock(batch,GraniteBlock.Index,
                        new Color(232,185,162),1,ref location,env);
                    batch.FlatBatch(1).QueueBoundingBox(new BoundingBox(new Vector3(cell)-new Vector3(.003f),
                        new Vector3(cell)+new Vector3(1.003f)),new Color(255,118,65));
                }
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
        line = new(new PonderAssembly());
        var crank = Put(Part.Crank,0,0,1);
        Put(Part.StrokeRod,1,0,1);
        var shoe = Put(Part.Roller,2,0);
        var timer = Put(Part.Timer,0,-1,1);
        Put(Part.Cable,1,-1);
        line.Advance(0);
        shoe.TryLoad(steel,0,true);
        shoe.Exit=1;
        for (int i=0;i<24;i++) {
            crank.Turns=timer.Turns=i/24f;
            shoe.Travel=i<=12 ? Math.Max(0,.36f*(crank.Extension-.5f)) : .18f;
            Shoot($"Stroke-{i:00}",new(2,3,6),new(1.5f,.4f,0),3.85f);
        }
        line = new(new PonderAssembly());
        var lift = Put(Part.Elevator,0,0,1);
        var slope = new Station(new Point3(1,1,0),Part.Chute,1);
        line.Add(slope);
        Put(Part.Roller,2,0,1);
        line.Advance(0);
        lift.TryLoad(CopperIngotBlock.Index,1,true);
        for (int i=0;i<=16;i++) {
            lift.Lift = i<=8 ? i/8f : 1-(i-8)/8f;
            if (i>8) {
                lift.Clear();
                slope.TryLoad(CopperIngotBlock.Index,1);
                slope.Travel = (i-8)/8f-.5f;
            }
            Shoot($"Lift-{i:00}",new(3.7f,5.6f,7),new(1.5f,.92f,.5f),4.45f);
        }
        foreach (var kind in new[]{ Part.StampHead,Part.CrushHead }) {
            line=new(new PonderAssembly());
            var motor = Put(Part.Crank,0,0,1);
            Put(kind,1,0,1);
            var vise = Put(Part.Fixture,2,0);
            line.Advance(0);
            vise.TryLoad(kind==Part.StampHead?steel:ore,0,true);
            for (int i=0;i<24;i++) {
                motor.Turns=i/24f;
                Shoot($"{kind}-{i:00}",new(2,2.4f,6),new(1.5f,.48f,.5f),3.55f);
            }
        }
        line=new WorkshopLine(new PonderAssembly());
        Put(Part.Truss,0,0);
        Put(Part.Latch,1,0);
        Put(Part.Spanner,2,0,0);
        Shoot("Assembly-kit",new(4,3,8),new(1.5f,.5f,.5f),4.24f);
        line=new WorkshopLine(new PonderAssembly());
        Put(Part.Truss,0,0);
        var upright=Put(Part.Steering,1,0);
        Shoot("Vehicle-Outer",new(7,2,4),new(.891f,.514f,.562f),2.65f);
        upright.Steer=.46f;
        Shoot("Vehicle-Inboard",new(-4,2,8),new(.99f,.48f,.5f),2.79f);
        Shoot("Vehicle-Lock",new(3,8,4),new(.78f,.64f,.5f),3.41f);
        Shoot("Vehicle-Axle",new(1,2,9),new(.87f,.5f,.5f),2.6f);
        Put(Part.Truss,2,0);
        Shoot("Vehicle-Through",new(2,4,9),new(1.5f,.5f,.5f),3.78f);
        using var trace=new StreamWriter(Path.Combine(output,"platform-contact.csv"));
        PlatformPreview.Check(trace,(assembly,deck,name)=> {
            line=assembly;
            if (name.StartsWith("Unit-")) {
                var drive=assembly.Stations.Single(s=>s.Kind.IsPlatformDrive());
                var center=new Vector3(drive.Position)+new Vector3(.5f);
                var (eye,aim,width)=drive.Kind switch {
                    Part.Turntable => (new Vector3(3.8f,4.6f,8),new Vector3(.66f,1,-.6f),6.93f),
                    Part.Hinge => (new Vector3(4.7f,2.6f,-6.9f),new Vector3(.75f,1.16f,.66f),8.55f),
                    Part.RackDrive => (new Vector3(9,6,4),new Vector3(0,.26f,4.5f),12.6f),
                    Part.Winch => (new Vector3(7,1.8f,3.8f),new Vector3(0,-2.24f,.58f),10.25f),
                    _ => (new Vector3(7.8f,3.5f,3.6f),new Vector3(0,0,2.55f),8.35f)
                };
                Shoot(name,eye,center+aim,width,deck);
                if (name=="Unit-Hinge-half") {
                    Shoot("Hinge-side",new(2,2,7),center+new Vector3(.69f,1.1f,.65f),6.55f);
                    Shoot("Hinge-shaft",new(-6.5f,3.7f,-2.65f),center+new Vector3(.6f,1.1f,.68f),8.25f);
                }
                if (name=="Unit-Winch-half")
                    Shoot("Sheave-detail",new(8,-1.6f,2.5f),center+new Vector3(-.08f,-.1f,.55f),2.95f,deck);
                if (name=="Unit-RackDrive-half") {
                    Shoot("Rail-detail",new(6,2,2.8f),center+new Vector3(0,.46f,drive.Displacement),3.85f,deck);
                    Shoot("Pinion-detail",new(4,1.6f,6),center+new Vector3(0,-.11f,drive.Displacement),1.39f,deck);
                }
                return;
            }
            bool up = name.StartsWith("Hoist");
            if (name.Contains("-frame-")) {
                Shoot(name,up?new(5.1f,3.2f,-7.8f):new(8.8f,3.8f,-5.8f),new(7.31f,up?12.9f:12.1f,up?7.1f:8.04f),
                    up?10.5f:8.65f,deck);
                if (name=="Hoist-frame-high") Shoot("Assembly-lock",new(5.6f,3.2f,-9),
                    deck.Position+new Vector3(1.5f,2.45f,.5f),3.1f,deck);
                return;
            }
            Shoot(name, new(6.8f,4.2f,-5.9f), new(6.35f,up ? 11.6f : 10.75f,up ? 7.55f : 9.02f),
                up ? 7.7f : 7.1f, deck);
        },(assembly,deck,rider,barrier,name)=> {
            line=assembly;
            bool lift=name.StartsWith("Hoist");
            Shoot(name,lift ? new(6.6f,.06f,-2.9f) : new(7,2.5f,-1.6f),
                lift ? new(15.23f,12.47f,7.6f) : new(15.26f,11.08f,8.69f),
                lift ? 8.5f : 7.1f,deck,rider,barrier);
            if (lift) Shoot("Hoist-seat",new(4.4f,-2.7f,-4.9f),new(15.5f,11.45f,7.45f),4.25f,deck);
            else Shoot("Traverse-seat",new(4.4f,1.47f,-1.6f),new(15.5f,10.36f,8.02f),4.6f,deck);
        },(assembly,deck,cells,name,eye,target,width)=> {
            line=assembly;
            surroundings=cells;
            Shoot(name,eye,target,width,deck);
            surroundings=null;
        },(body,cells,name,eye,target,width)=> {
            line=new WorkshopLine(new PonderAssembly());
            vehicle=body;
            surroundings=cells;
            Shoot(name,eye,target,width);
            vehicle=null;
            surroundings=null;
        });
        Display.RenderTarget = null;
        if(seen.Count!=Enum.GetValues<Part>().Length) throw new Exception("Missing motion case");
        Console.WriteLine($"PASS motion views for {seen.Count} parts, 24 poses per tool and all coupling modes");
    }

    // A test mannequin and the actual host collider. Never added to the game.
    static void DrawProbe(FlatBatch3D batch,ComponentBody body) {
        var boots=new Color(47,55,60);
        var suit=new Color(43,109,122);
        var helmet=new Color(245,175,61);
        void Box(float x,float y,float z,float w,float h,float d,Color c) {
            Vector3 p=body.Position+new Vector3(x-w/2,y,z-d/2);
            Vector3 a=w*Vector3.UnitX,b=h*Vector3.UnitY,k=d*Vector3.UnitZ;
            Color Shade(float f)=>new((int)(c.R*f),(int)(c.G*f),(int)(c.B*f));
            batch.QueueQuad(p,p+a,p+a+b,p+b,Shade(.8f));
            batch.QueueQuad(p+k,p+a+k,p+a+k+b,p+b+k,Shade(.7f));
            batch.QueueQuad(p,p+k,p+k+b,p+b,Shade(.64f));
            batch.QueueQuad(p+a,p+a+k,p+a+k+b,p+a+b,Shade(.92f));
            batch.QueueQuad(p+b,p+b+a,p+b+a+k,p+b+k,c);
            batch.QueueQuad(p,p+a,p+a+k,p+k,Shade(.55f));
        }
        foreach (int side in new[]{-1,1}) {
            Box(.039f,0,side*.124f,.34f,.14f,.19f,boots);
            Box(0,.14f,side*.124f,.223f,.62f,.18f,suit);
            Box(0,.82f,side*.295f,.175f,.53f,.11f,suit);
            Box(.01f,.73f,side*.295f,.168f,.135f,.11f,boots);
        }
        Box(0,.72f,0,.287f,.64f,.45f,suit);
        Box(0,.764f,0,.308f,.062f,.458f,boots);
        Box(0,1.14f,0,.299f,.067f,.464f,new Color(213,221,206));
        Box(0,1.36f,0,.277f,.306f,.316f,new Color(190,151,112));
        Box(.132f,1.482f,0,.055f,.093f,.322f,boots);
        Box(0,1.605f,0,.382f,.154f,.397f,helmet);
        Box(.038f,1.603f,0,.45f,.043f,.42f,helmet);
        Box(0,1.759f,0,.26f,.041f,.323f,helmet);
        batch.QueueBoundingBox(body.BoundingBox,new Color(133,221,188));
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
        var mobile=new[]{Part.Carrier,Part.PowerDock,Part.ItemDock,Part.Drill,Part.Grab,Part.Saw,Part.Mill,Part.Tiller}
            .Select(k=>new Station(default,k,0)).ToArray();
        float shutterClear=1,fingerClear=1,rollClear=1;
        float deepest=1;
        for (int k=0;k<=360;k++) {
            foreach (var unit in mobile) {
                unit.Turns=k/360f;
                Motion.PoseParts(unit,null,parts);
                if (unit.Kind==Part.Tiller) {
                    var tine=Bounds("Tines");
                    var slide=Bounds("HoeDrop");
                    Require(tine.Max.Y>=slide.Min.Y && slide.Max.Y>=Bounds("HoeArm").Min.Y,"Cultivator separated",k);
                    deepest=Math.Min(deepest,tine.Min.Y);
                }
                if (unit.Kind==Part.ItemDock) shutterClear=Math.Min(shutterClear,.5f-Bounds("Shutter").Max.Z);
                float minus=-1,plus=1;
                foreach (var pose in parts) {
                    var verts=WorkshopMeshes.Get(pose.Name).Vertices;
                    for (int j=0;j<verts.Count;j++) {
                        var point=Vector3.Transform(verts.Array[j].Position,pose.Matrix);
                        if (unit.Kind==Part.Tiller) continue;
                        if (Math.Abs(point.X)>.5001f || Math.Abs(point.Z)>.5001f || point.Y<0 || point.Y>1)
                            throw new InvalidDataException($"{unit.Kind} protrudes at {point} on sample {k}");
                        if (unit.Kind is Part.Grab or Part.Mill) {
                            float d=unit.Kind==Part.Grab ? point.X : point.Z;
                            if (pose.Matrix.Translation.X+pose.Matrix.Translation.Z< (unit.Kind==Part.Grab ? .141f : 0))
                                minus=Math.Max(minus,d);
                            else plus=Math.Min(plus,d);
                        }
                    }
                }
                if (unit.Kind==Part.Grab) fingerClear=Math.Min(fingerClear,plus-minus);
                if (unit.Kind==Part.Mill) rollClear=Math.Min(rollClear,plus-minus);
            }
        }
        Require(shutterClear>0 && fingerClear>0 && rollClear>0 && deepest is <-1.0625f and >-1.13f,"Bad end stop",360);
        Console.WriteLine($"PASS mobile 361 phases, shutter gap {shutterClear:F4}, finger gap {fingerClear:F4}, mill nip {rollClear:F4}, tine bottom {deepest:F4}.");
        // Separating plane normal to the steering axis of the half-shaft. Check
        // the complete seat, including its mounting bolts, against the rolling rim.
        float Outermost(string name,Vector3 direction) {
            var pose=parts.Single(p=>p.Name==name);
            var vertices=WorkshopMeshes.Get(name).Vertices;
            float limit=float.MinValue;
            for (int i=0;i<vertices.Count;i++)
                limit=Math.Max(limit,Vector3.Dot(direction,Vector3.Transform(vertices.Array[i].Position,pose.Matrix)));
            return limit;
        }
        float fanGap=1,propGap=1,edgeGap=1,roadGap=0,hubGap=1;
        var units=new[]{Part.Steering,Part.Wheel,Part.Propeller,Part.Motor,Part.LiftFan}
            .Select(kind=>new Station(default,kind,0)).ToArray();
        foreach (var unit in units) {
            var icon=WorkshopMeshes.Icon(unit.Kind).Vertices;
            for (int j=0;j<icon.Count;j++)
                Require(icon.Array[j].Position.Y>=-.431f,"Detached icon on "+unit.Kind,j);
            for (int k=0;k<=360;k++) {
                unit.Turns=k/360f;
                unit.Steer=unit.Kind is Part.Steering or Part.Propeller ? .46f*MathF.Sin(unit.Turns*MathF.Tau) : 0;
                Motion.PoseParts(unit,null,parts);
                if (unit.Kind is Part.Steering or Part.Wheel) {
                    var tire=Bounds("RoadTire");
                    roadGap=Math.Max(roadGap,tire.Min.Y);
                    edgeGap=Math.Min(edgeGap,.5f-Math.Max(tire.Max.Z,-tire.Min.Z));
                    var pin=Bounds("KingPin");
                    var seat=unit.Kind==Part.Wheel ? "DriveMount" : "SteerMount";
                    var mount=Bounds(seat);
                    var axis=parts.Single(p=>p.Name=="KingPin").Matrix.Right;
                    hubGap=Math.Min(hubGap,-Outermost(seat,-axis)-Outermost("RoadTire",axis));
                    Require(tire.Min.Y>=-.0001f && pin.Min.X>0 && pin.Min.X<tire.Max.X &&
                        pin.Max.X>mount.Min.X && mount.Max.X>=.4999f &&
                        mount.Min.Z<-.41f && mount.Max.Z>.41f,"Wheel lost its frame or hub",k);
                }
                foreach (var pose in parts) {
                    var vertices=WorkshopMeshes.Get(pose.Name).Vertices;
                    for (int j=0;j<vertices.Count;j++) {
                        var v=Vector3.Transform(vertices.Array[j].Position,pose.Matrix);
                        if (Math.Abs(v.X)>.5001f || Math.Abs(v.Z)>.5001f || v.Y<-.0001f || v.Y>1.0001f)
                            throw new InvalidDataException($"{unit.Kind} escaped cell at {k}: {v}");
                        // The inner radius of the duct is measured at its 24 flat faces.
                        float r=.397f*MathF.Cos(MathF.PI/24);
                        if (pose.Name=="Impeller")
                            fanGap=Math.Min(fanGap,r-new Vector2(v.X,v.Z).Length());
                        if (pose.Name=="Screw")
                            propGap=Math.Min(propGap,r-new Vector2(v.X,v.Y-.5f).Length());
                    }
                }
            }
        }
        Require(hubGap>.01f && edgeGap>0 && roadGap<.006f && fanGap>.02f && propGap>.02f,"Running gear clearance",360);
        Console.WriteLine($"PASS vehicle 361 phases, max tread gap {roadGap:F4}, edge {edgeGap:F4}, hub to bracket {hubGap:F4}, duct gaps {fanGap:F4}/{propGap:F4}.");
        var trolley=new Station(default,Part.RackDrive,0);
        var teeth=WorkshopMeshes.Get("RackPinion").Vertices;
        float baseGap=1,sideGap=1;
        for (int k=0;k<=360;k++) {
            trolley.Displacement=k/360f;
            Motion.PoseParts(trolley,null,parts);
            var wheel=parts.Single(p=>p.Name=="RackPinion").Matrix;
            for (int n=0;n<teeth.Count;n++) {
                var point=Vector3.Transform(teeth.Array[n].Position,wheel);
                baseGap=Math.Min(baseGap,point.Y-.1895f);
                if (point.Y>.2385f) continue;
                float centre=MathF.Round(8*point.Z-.5f)/8+.0625f;
                sideGap=Math.Min(sideGap,Math.Abs(point.Z-centre)-.032f);
            }
            Require(Bounds("RackPinion").Min.Y<.2385f,"Pinion lost mesh",k);
        }
        Require(sideGap>.001f && baseGap>.006f,"Rack teeth collide",360);
        Console.WriteLine($"PASS 361 rack positions, pinion tip to bed {baseGap:F4}, side clearance {sideGap:F4}");
        foreach (var tool in new[]{"FlatPunch","ToothPunch"}) {
            parts.Clear();
            parts.Add(new(tool,Matrix.CreateTranslation(0,-Layout.RamTravel,0)));
            var low = Bounds(tool);
            Require(low.Min.Y > Layout.DeckHeight && low.Min.Y < Layout.DeckHeight+.014f, "Wrong tool height",180);
            var vertices = WorkshopMeshes.Get(tool).Vertices;
            for (int n=0;n<vertices.Count;n++) {
                var pt = vertices.Array[n].Position;
                if (pt.Y-Layout.RamTravel < .57f && pt.Z > .7f)
                    Require(Math.Abs(pt.Z-1)<(tool=="FlatPunch"?.114f:.1425f),"Tool hits closed jaws",180);
            }
        }
        var line = new WorkshopLine(new PonderAssembly());
        var slider = new Station(default, Part.Crank, 0);
        var extension = new Station(slider.Forward, Part.StrokeRod, 0);
        var receiver = new Station(extension.Forward, Part.Roller, 1);
        line.Add(slider);
        line.Add(extension);
        line.Add(receiver);
        line.Advance(0);
        for (int i = 0; i <= 360; i++) {
            slider.Turns = i / 360f;
            Motion.PoseParts(slider, line, parts);
            var pin = Bounds("StrokePin");
            Require(pin.Min.Z < Bounds("CrankSlide").Max.Z, "Piston left the crosshead", i);
            foreach (float radius in new[] { .114f, .1425f, .189f }) {
                Motion.PoseParts(extension, line, parts, stockRadius: radius);
                var shaft = Bounds("SlideBar");
                var shoe = Bounds("FeedShoe");
                Require(Math.Abs(shaft.Min.Z + 1 - pin.Max.Z) < .0002f, "Gap at rod joint", i);
                Require(shaft.Max.Z > shoe.Min.Z && shaft.Max.Z < shoe.Max.Z &&
                    Math.Abs(shoe.Max.Z + radius - (.82f + slider.Extension * .36f)) < .0002f,
                    "Piston passes through shoe or misses stock", i);
            }
        }
        line.Rotate(extension, 1);
        line.Advance(0);
        for (int i = 0; i <= 360; i++) {
            slider.Turns = i / 360f;
            Motion.PoseParts(slider, line, parts);
            Require(Bounds("StrokePin").Max.Z < .5f && Bounds("CrankSlide").Max.Z < .5f,
                "Detached crank collides with the adjacent block", i);
            Motion.PoseParts(extension, line, parts);
            var bar = Bounds("SlideBar");
            Require(bar.Min.Z > -.5f && bar.Max.Z < .5f, "Loose rod crosses its cell", i);
        }
        line = new(new PonderAssembly());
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
