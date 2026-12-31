using Engine;
using Engine.Graphics;
using Game;

namespace OpenWorkshop;

/// <summary>Blender exports convex flat-shaded polygons. Units are 1/10000 of a block.</summary>
internal static class WorkshopMeshes {
    static readonly Dictionary<string, BlockMesh> Parts = [];
    readonly record struct Facet(int Start, int Length, Vector3 Normal);
    static readonly Dictionary<string, List<Facet>> Facets = [];
    static readonly Dictionary<string, List<(int Index,float U)>> Tracks = [];
    static readonly BlockMesh[,] Bodies = new BlockMesh[Enum.GetValues<Part>().Length, Mounting.Count];
    static readonly BlockMesh[] Icons = new BlockMesh[Enum.GetValues<Part>().Length];
    public static Texture2D Skin { get; private set; } = null!;
    static readonly BlockMesh[] LockedLatches=new BlockMesh[Mounting.Count];
    public static BlockMesh Body(Part kind, Mounting frame, bool locked=false) =>
        kind==Part.Latch && locked ? LockedLatches[frame.Index] : Bodies[(int)kind,frame.Index];
    public static BlockMesh Icon(Part kind) => Icons[(int)kind];
    public static BlockMesh Get(string part) => Parts[part];
    public static Matrix Basis(int face) => face == 4 ? Mounting.For(Part.Rod,4).Basis : new Mounting(face & 3).Basis;
    public static void Read(Stream source) {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, true);
        if (new string(reader.ReadChars(4)) != "OW03") throw new InvalidDataException("Unsupported workshop model.");
        int groups = reader.ReadUInt16();
        Parts.Clear();
        Facets.Clear();
        Tracks.Clear();
        for (int i = 0; i < groups; i++) {
            string name = reader.ReadString();
            var mesh = new BlockMesh();
            List<Facet> facets = [];
            List<(int,float)> track = [];
            int count = reader.ReadUInt16();
            for (int j = 0; j < count; j++) {
                int n = reader.ReadByte();
                byte flags = reader.ReadByte();
                bool emissive = (flags & 1) != 0;
                var normal = new Vector3(reader.ReadSByte(), reader.ReadSByte(), reader.ReadSByte()) / 127f;
                byte face = (byte)CellFace.Vector3ToFace(normal);
                float shade = Math.Min(1, LightingManager.CalculateLighting(normal));
                var tint = new Color(shade, shade, shade, 1f);
                int start = mesh.Vertices.Count;
                if (!emissive) facets.Add(new(start, n, normal));
                for (int k = 0; k < n; k++) {
                    var pos = new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) * .0001f;
                    float u = reader.ReadUInt16() / 65535f;
                    float v = reader.ReadUInt16() / 65535f;
                    if ((flags & 2) != 0) track.Add((mesh.Vertices.Count,u));
                    mesh.Vertices.Add(new BlockMeshVertex {
                        Position = pos, Face = face, TextureCoordinates = new Vector2(u, v),
                        Color = emissive ? Color.White : tint, IsEmissive = emissive
                    });
                    if (k >= 2) {
                        mesh.Indices.Add(start);
                        mesh.Indices.Add(start + k);
                        mesh.Indices.Add(start + k - 1);
                    }
                }
            }
            Parts.Add(name, mesh);
            Facets.Add(name, facets);
            if (track.Count != 0) Tracks.Add(name,track);
        }
    }

    // DrawMeshBlock copies the transformed vertices into its batch immediately. Reuse the
    // moving mesh on the render thread and keep terrain meshes immutable on terrain workers.
    public static BlockMesh Lit(string name, Matrix transform, float phase = 0, bool copy = false) {
        var mesh = Parts[name];
        if (copy) {
            mesh = new BlockMesh();
            mesh.AppendBlockMesh(Parts[name]);
        }
        if (Tracks.TryGetValue(name,out var strip)) {
            float length = name == "RubberBelt" ? Layout.FeederLength : Layout.BeltLength;
            float shift = (1 - phase) * length * 64 / Skin.Width;
            foreach (var v in strip) mesh.Vertices.Array[v.Index].TextureCoordinates.X = v.U + shift;
        }
        foreach (var facet in Facets[name]) {
            var normal = Vector3.TransformNormal(facet.Normal,transform);
            float light = LightingManager.CalculateLighting(normal);
            var tint = new Color(light,light,light,1);
            for (int i = facet.Start; i < facet.Start + facet.Length; i++)
                mesh.Vertices.Array[i].Color = tint;
        }
        return mesh;
    }

    public static void Initialize() {
        Skin = ContentManager.Get<Texture2D>("Workshop/Metal");
        foreach (Part kind in Enum.GetValues<Part>()) {
            foreach (var frame in Mounting.All(kind)) {
                BlockMesh body = new();
                body.AppendBlockMesh(Lit(kind.ToString(),frame.Basis));
                if (kind==Part.Latch) {
                    var locked=new BlockMesh();
                    locked.AppendBlockMesh(body);
                    locked.AppendBlockMesh(Lit("JawLocked",frame.Basis));
                    locked.TransformPositions(frame.Basis * Matrix.CreateTranslation(.5f,0,.5f));
                    LockedLatches[frame.Index]=locked;
                    body.AppendBlockMesh(Lit("JawOpen",frame.Basis));
                }
                body.TransformPositions(frame.Basis * Matrix.CreateTranslation(.5f,0,.5f));
                Bodies[(int)kind,frame.Index] = body;
            }
            BlockMesh icon = new();
            icon.AppendBlockMesh(Lit(kind.ToString(), Matrix.Identity));
            if (kind==Part.Latch) icon.AppendBlockMesh(Lit("JawOpen",Matrix.Identity));
            var sample = new Station(default, kind, 0);
            var parts = new List<Pose>();
            Motion.PoseParts(sample, null, parts);
            foreach (var pose in parts) {
                BlockMesh moving = new();
                moving.AppendBlockMesh(Lit(pose.Name, pose.Matrix, pose.SurfacePhase));
                moving.TransformPositions(pose.Matrix);
                icon.AppendBlockMesh(moving);
            }
            // Present the hub, rudder and float in inventory. Keep the mounting rail behind them.
            if (kind is Part.Wheel or Part.Steering or Part.Propeller or Part.Pontoon or Part.LiftFan)
                icon.TransformPositions(Matrix.CreateRotationY(MathF.PI));
            float origin = kind.IsTable() ? .265f : kind.IsBar() ? Layout.AxisHeight : .43f;
            if (kind==Part.Tiller) icon.TransformPositions(Matrix.CreateTranslation(0,.06f,-.21f)*Matrix.CreateScale(.58f));
            else if (kind is Part.StampHead or Part.CrushHead) icon.TransformPositions(Matrix.CreateTranslation(0,-.5f,-.36f)*Matrix.CreateScale(.81f));
            else if (kind == Part.Elevator) icon.TransformPositions(Matrix.CreateTranslation(0,-.9f,0) * Matrix.CreateScale(.72f));
            else if (kind == Part.Chute) icon.TransformPositions(Matrix.CreateTranslation(0,.05f,0));
            else if (kind.IsControl() && kind is not (Part.Cable or Part.Pushrod))
                icon.TransformPositions(Matrix.CreateTranslation(0,-.5f,-.36f) * Matrix.CreateScale(.89f));
            else icon.TransformPositions(Matrix.CreateTranslation(0, -origin, 0));
            Icons[(int)kind] = icon;
        }
    }
}

internal readonly record struct Pose(string Name, Matrix Matrix, float SurfacePhase = 0);
internal static class Motion {
    static Matrix Move(float x, float y, float z) => Matrix.CreateTranslation(x, y, z);

    // Parked modules use terrain coordinates. A launched vehicle owns a rotated local grid.
    // Never infer an inboard end from the driver's position or from nearby scenery.
    static void AddMounts(Station s, WorkshopLine? line, VehicleGrid? vehicle, List<Pose> parts) {
        bool FrameAt(Point3 offset) {
            var p=s.Position+offset;
            return vehicle!=null ? StructureAssembly.Is(vehicle.At(p),Part.Truss) : line?.At(p)?.Kind==Part.Truss;
        }
        bool wheel=s.Kind is Part.Wheel or Part.Steering;
        var right=Layout.Steps[(s.Face+1)&3];
        bool positive=line==null && vehicle==null || FrameAt(right); // one inboard end in inventory
        bool negative=FrameAt(-right);
        if (!positive && !negative) {
            // The assembly also accepts a frame at the end of the beam or overhead.
            // Carry one side of the hub on a bent bracket outside the tyre sweep.
            var front=Layout.Steps[s.Face];
            float angle;
            if (FrameAt(front)) angle=0;
            else if (FrameAt(-front)) angle=MathF.PI;
            else if (FrameAt(Point3.UnitY)) angle=-MathF.PI/2;
            else if (FrameAt(-Point3.UnitY)) angle=MathF.PI/2;
            else return;
            parts.Add(new("ReturnArm",Matrix.CreateRotationX(angle)*Move(0,.5f,0)));
            positive=true;
        }
        for (int side=0;side<2;side++) {
            if (side==0 ? !positive : !negative) continue;
            var handed=side==0 ? Matrix.Identity : Matrix.CreateRotationY(MathF.PI);
            if (wheel) {
                var seat=handed*Move(0,VehicleBody.TireRadius,0);
                parts.Add(new(s.Kind==Part.Steering ? "SteerMount" : "DriveMount",seat));
                parts.Add(new("KingPin",Matrix.CreateRotationY(s.Steer)*seat));
            } else parts.Add(new("SideRail",handed*Move(0,.5f,0)));
        }
    }

    public static void PoseParts(Station s, WorkshopLine? line, List<Pose> parts, float stockHeight = 0,
        float stockRadius = .114f, VehicleGrid? vehicle = null) {
        parts.Clear();
        if (s.Kind.IsControl()) {
            ControlParts(s, line == null, parts, stockHeight);
            return;
        }
        float a = s.Phase * MathF.Tau;
        switch (s.Kind) {
            case Part.Wheel:
            case Part.Steering:
                var hub=Matrix.CreateRotationY(s.Steer)*Move(0,VehicleBody.TireRadius,0);
                var rim=Matrix.CreateRotationX(a)*hub;
                parts.Add(new("RoadTire",rim));
                if (s.Kind==Part.Steering) parts.Add(new("SteerRing",rim));
                AddMounts(s,line,vehicle,parts);
                return;
            case Part.Pontoon:
            case Part.LiftFan:
                AddMounts(s,line,vehicle,parts);
                if (s.Kind==Part.LiftFan) parts.Add(new("Impeller",Matrix.CreateRotationY(a)*Move(0,.5f,0)));
                return;
            case Part.Propeller:
                parts.Add(new("Screw",Matrix.CreateRotationZ(a)*Move(0,.5f,0)));
                parts.Add(new("Rudder",Matrix.CreateRotationY(s.Steer)*Move(0,.5f,-.28f)));
                return;
            case Part.Motor:
                parts.Add(new("MotorFan",Matrix.CreateRotationX(a)*Move(.426f,.5f,0)));
                return;
            case Part.Carrier:
            case Part.PowerDock:
                for (int i=0;i<(s.Kind==Part.Carrier ? 4 : 1);i++)
                    parts.Add(new("DriveKey",Matrix.CreateRotationZ(a)*Move(0,.5f,.4745f)*WorkshopMeshes.Basis(i)));
                return;
            case Part.ItemDock:
                parts.Add(new("Shutter",Move(0,.65f+.095f*(1-MathF.Cos(2*a)),.466f)));
                return;
            case Part.Mill:
                for (int sign=-1;sign<=1;sign+=2)
                    parts.Add(new("MillRoll",Matrix.CreateRotationX(-a*sign)*Move(0,.621f,.183f*sign)));
                return;
            case Part.Saw:
                parts.Add(new("SawWheel",Matrix.CreateRotationX(2*a)*Move(0,.48f,.158f)));
                return;
            case Part.Drill:
                parts.Add(new("DrillBit",Matrix.CreateRotationZ(-3*a)*Move(0,.526f,.033f)));
                return;
            case Part.Grab:
                float fingerGap=.218f-.101f*MathF.Cos(a);
                for (int sign=-1;sign<=1;sign+=2) parts.Add(new("Finger",Move(fingerGap*sign,.457f,.141f)));
                return;
            case Part.Tiller:
                float hoeReach=s.ToolReach || line==null ? 1 : 0;
                float hoeSpan=.265f+hoeReach*.505f;
                float hoeLength=.347f+hoeReach*(1.07f+.155f*MathF.Cos(a));
                parts.Add(new("HoeArm",Matrix.CreateScale(1,1,hoeSpan)*Move(0,.7f,.1f+hoeSpan/2)));
                parts.Add(new("HoeCollar",Move(0,.7f,.1f+hoeSpan)));
                parts.Add(new("HoeDrop",Matrix.CreateScale(1,hoeLength,1)*Move(0,.7f,.1f+hoeSpan)));
                parts.Add(new("Tines",Matrix.CreateRotationX(.36f*MathF.Sin(a))*Move(0,.7f-hoeLength,.1f+hoeSpan)));
                return;
            case Part.Helm:
            case Part.Truss:
            case Part.Latch:
            case Part.Spanner:
            case Part.Platform:
            case Part.Rack:
            case Part.EndStop:
                return;
            case Part.Turntable:
            case Part.Hinge: {
                Matrix socket=s.Kind==Part.Turntable ? Move(0,1,0) : Matrix.CreateRotationX(MathF.PI/2)*Move(0,.5f,.5f);
                parts.Add(new("IndexFlange",Matrix.CreateRotationY(s.Displacement*MathF.PI/2)*socket));
                break;
            }
            case Part.RackDrive: {
                var slidePose=Move(0,0,s.Displacement);
                parts.Add(new("Trolley",slidePose));
                parts.Add(new("RackPinion",Matrix.CreateRotationX(s.Displacement*MathF.Tau)*Move(0,.376f,0)*slidePose));
                break;
            }
            case Part.Winch: {
                parts.Add(new("WinchDrum",Matrix.CreateScale(1,1.55f,1.55f)*
                    Matrix.CreateRotationX(s.Displacement/.19f)*Move(0,.61f,0)));
                if (line?.At(s.Forward) is { Kind:Part.Pulley } at && at.Face==s.Face)
                    parts.Add(new("WireRope",Matrix.CreateScale(1,1,.81f)*Move(0,.8f,0)));
                break;
            }
            case Part.Pulley: {
                var reel=line?.At(s.Position-Layout.Steps[s.Face]);
                bool linked=reel is { Kind:Part.Winch } && reel.Face==s.Face;
                float drop=linked ? reel!.Displacement : 0;
                parts.Add(new("Sheave",Matrix.CreateRotationX(drop/.19f)*Move(0,.61f,-.19f)));
                if (linked) {
                    parts.Add(new("WireRope",Matrix.CreateScale(1,1,.61f+drop)*
                        Matrix.CreateRotationX(MathF.PI/2)*Move(0,.61f,0)));
                    parts.Add(new("Clevis",Move(0,-drop,0)));
                }
                break;
            }
            case Part.Piston: {
                float step=s.Displacement/7;
                for (int i=0;i<7;i++) parts.Add(new("Tube"+i,Move(0,.5f,.45f+(i+1)*step)));
                parts.Add(new("PistonFace",Move(0,.5f,.5f+s.Displacement)));
                break;
            }
            case Part.Hoist:
            case Part.Traverse: {
                bool up = s.Kind == Part.Hoist;
                // A stopped carriage holds the drum, even while its input shaft idles.
                float angle = s.Displacement / (up ? .122f : -.146f);
                parts.Add(up ? new("WinchDrum",Matrix.CreateRotationX(angle)*Move(0,.801f,-.212f)) :
                    new("RackWheel",Matrix.CreateRotationX(angle)*Move(0,.656f,.283f)));
                if (s.Displacement > .001f) {
                    if (up) {
                        parts.Add(new("LiftFoot",Matrix.Identity));
                        parts.Add(new("LiftSaddle",Matrix.CreateScale(1,Math.Min(1,s.Displacement/.2f),1) *
                            Move(0,s.Displacement,1)));
                    } else {
                        parts.Add(new("RackSaddle",Move(0,0,.5f+s.Displacement)));
                    }
                    float length = s.Displacement/4;
                    var basis = up ? Matrix.CreateRotationX(-MathF.PI/2)*Move(0,.10f,1) : Move(0,.126f,.48f);
                    for (int i=0;i<4;i++)
                        parts.Add(new("RailStage"+i,Matrix.CreateScale(1,1,length+.022f) *
                            Move(0,0,i*length)*basis));
                }
                break;
            }
            case Part.StampHead:
            case Part.CrushHead: {
                float stroke = s.Actuator?.Extension ?? 0;
                if (line != null && (line.At(s.Forward) is not { Kind: Part.Fixture } target ||
                    (target.Face & 1) == (s.Face & 1) || line.Conflicted(s.Forward))) return;
                Matrix carriage = Move(0,-Layout.RamTravel*stroke,0);
                parts.Add(new("ToolSlide",carriage));
                parts.Add(new(s.Kind == Part.StampHead ? "FlatPunch" : "ToothPunch",carriage));
                break;
            }
            case Part.Fixture:
                for (int side=-1;side<=1;side+=2) {
                    float openingWidth = .29f - s.Grip*(.29f - Math.Min(.225f,stockRadius+.006f));
                    parts.Add(new("ClampJaw",Move(side*(openingWidth+.041f),0,0)));
                }
                break;
            case Part.Elevator:
                parts.Add(new("LiftTray",Move(0,s.Lift,0)));
                for (int side = -1; side <= 1; side += 2) {
                    for (int top = 0; top < 2; top++)
                        parts.Add(new("ChainWheel",Matrix.CreateRotationX(-s.Lift/.104f) *
                            Move(.392f*side,.265f+top*1.38f,0)));
                    for (int j=0;j<8;j++) {
                        float rise = (j*.17f+s.Lift) % 1.36f;
                        parts.Add(new("ChainPin",Move(.392f*side,.265f+rise,-.104f)));
                        parts.Add(new("ChainPin",Move(.392f*side,1.645f-rise,.104f)));
                    }
                }
                break;
            case Part.Chute:
                return;
            case Part.Timer:
                parts.Add(new("TimingDisc", Matrix.CreateRotationX((s.Cycle-.25f)*MathF.Tau)*Move(0,.5f,-.18f)));
                parts.Add(new("TimingPin",Move(0,.5f,s.Pulse ? .105f : .03f)));
                return;
            case Part.Crank:
            case Part.StrokeRod: {
                var crank = s.Kind == Part.Crank ? s : s.Actuator;
                float travel = .36f * (crank?.Extension ?? 0);
                var next = line?.At(s.Forward);
                bool pushing = crank != null && next?.Kind == Part.Roller &&
                    line!.ToolAt(s.Forward) == crank && !line.Conflicted(s.Forward);
                // The rear pin follows the crank. Only a fitted output crosses the cell boundary.
                float tip = pushing ? .791f + travel - stockRadius :
                    crank != null && next?.Actuator == crank ? .66f + travel : .494f;
                if (s.Kind == Part.Crank) {
                    float turn = s.Cycle * MathF.Tau;
                    float y = .18f * MathF.Sin(turn);
                    parts.Add(new("CrankWeb",Matrix.CreateRotationX(turn)*Move(0,.5f,-.18f)));
                    parts.Add(new("BigEnd",Matrix.CreateRotationX(MathF.Asin(y/.46f)) *
                        Move(0,.5f+y,-.18f-.18f*MathF.Cos(turn))));
                    parts.Add(new("CrankSlide",Move(0,.5f,.10f+travel)));
                    float start = .12f + travel;
                    parts.Add(new("StrokePin", Matrix.CreateScale(1, 1, 2 * (tip - start)) * Move(0, .5f, start)));
                } else {
                    float rear = crank != null ? -.34f + travel : -.494f;
                    parts.Add(new("SlideBar", Matrix.CreateScale(1, 1, tip - rear) * Move(0, .5f, (rear + tip) / 2)));
                }
                if (pushing) parts.Add(new("FeedShoe", Move(0, 0, tip)));
                return;
            }
            case Part.Drive:
                parts.Add(new("Handwheel", Matrix.CreateRotationZ(Spin(s.Face)*a) * Move(0, Layout.AxisHeight, .302f)));
                break;
            case Part.Rod:
                Matrix bar = Matrix.CreateRotationZ(-a) * Move(0,Layout.AxisHeight,0);
                parts.Add(new("RodBar", bar));
                // Exactly one ferrule per joint. The positive end owns it in all three axes.
                if (line == null) parts.Add(new("Ferrule", Move(0,0,.292f) * bar));
                else if (s.HasPort(s.Face) && line.At(s.Forward)?.Kind == Part.Rod)
                    parts.Add(new("Ferrule", Move(0,0,.5f) * bar));
                return;
            case Part.Flywheel:
                parts.Add(new("Rotor", Matrix.CreateRotationZ(Spin(s.Face)*a) * Move(0,Layout.AxisHeight,0)));
                break;
            case Part.Outlet:
                parts.Add(new("OutputKey", Matrix.CreateRotationZ(Spin(s.Face)*a) * Move(0,Layout.AxisHeight,0)));
                break;
            case Part.Shaft:
                if (s.Coupling == Coupling.Distributor) {
                    parts.Add(new("Manifold", Move(0,Layout.AxisHeight,0)));
                    for (int port = 0; port < 6; port++) {
                        Matrix mount = Mount(s.Frame.LocalPort(port));
                        parts.Add(new("Socket",mount));
                        if (!s.HasFitting(port)) parts.Add(new("Blank",mount));
                    }
                    break;
                }
                parts.Add(new("BearingPair",Matrix.Identity));
                float spin = Spin(s.Face)*MathF.Tau;
                float gap = s.Coupling == Coupling.Neutral ? Layout.JawTravel : 0;
                Matrix input = Matrix.CreateRotationZ(spin * s.Phase);
                Matrix output = Matrix.CreateRotationZ(spin * s.OutputPhase);
                parts.Add(new("Jaw", input * Move(0, Layout.AxisHeight, -gap)));
                parts.Add(new("Jaw", BasisFor(2) * output * Move(0, Layout.AxisHeight, gap)));
                if (s.Coupling == Coupling.Straight) parts.Add(new("Spider", input * Move(0, Layout.AxisHeight, 0)));
                if (s.Coupling is Coupling.Reduce or Coupling.Multiply)
                    parts.Add(new("Planetary", BasisFor(s.Coupling == Coupling.Reduce ? 0 : 2) * Move(0, Layout.AxisHeight, 0)));
                break;
            case Part.Ram:
                // Eccentric pin drives a rigid .54 block link. Its lower bearing follows the slide.
                float offset = Layout.CrankRadius * MathF.Sin(a);
                parts.Add(new("Cam", Matrix.CreateRotationX(a) * Move(0, .79f, 0)));
                parts.Add(new("Link", Matrix.CreateRotationX(MathF.Asin(offset / Layout.LinkLength)) *
                    Move(0, .79f + Layout.CrankRadius * MathF.Cos(a), offset)));
                Matrix slide = Move(0, -Layout.RamTravel * s.Extension, 0);
                parts.Add(new("Slide", slide));
                var bed = line?.At(s.Forward);
                if (bed != null && line!.ToolAt(bed.Position) == s && !line.Conflicted(bed.Position)) {
                    if (bed.Kind.IsDie()) parts.Add(new("Press", slide));
                    if (bed.Kind == Part.Roller) {
                        // Split the stroke between two telescoping stages. Keep the shoe on the
                        // trailing face even for a broad plate, without moving the fixed cylinder.
                        float stroke = bed is { Busy: true, Travel: 0, Released: false }
                            ? Math.Min(.5f, s.Extension) : s.Extension;
                        float reach = Layout.ShuttleTravel * stroke;
                        float inset = Math.Max(0, stockRadius - .121f);
                        reach -= inset * Math.Min(1, 2 * stroke);
                        parts.Add(new("ShuttleGuide", Matrix.Identity));
                        parts.Add(new("ShuttleSleeve", Move(0, 0, .5f * reach)));
                        parts.Add(new("Shuttle", Move(0, 0, .42f + reach)));
                    }
                }
                break;
            default:
                if (s.Kind == Part.Belt) Web(s, parts);
                else if (s.Kind == Part.Feeder) parts.Add(new("RubberBelt", Matrix.Identity, s.Phase));
                else for (int j = -2; j <= 2; j++) {
                    if (Math.Abs(j) < 2 && (s.Kind.IsDie() || s.Kind == Part.Junction)) continue;
                    parts.Add(new("Drum", Matrix.CreateRotationX(2.6f * s.Turns * MathF.Tau + j * .9f) * Move(0, .385f, .195f * j)));
                }
                if (s.Kind == Part.Feeder) {
                    float opening = Math.Max(.114f, stockRadius) + .101f;
                    for (int sign = -1; sign <= 1; sign += 2)
                        parts.Add(new("Pinch", Matrix.CreateRotationY(sign * 3.5f * s.Turns * MathF.Tau) *
                            Move(opening * sign, .554f, -.254f)));
                }
                if (s.Kind == Part.Junction) {
                    parts.Add(new("Gate", Matrix.CreateRotationY(s.GateAngle) * Move(0, .432f, 0)));
                    parts.Add(new("Branch", BasisFor(s.Mirrored ? 3 : 1) * Move(0, .456f, 0)));
                }
                break;
        }
        if (line == null) return;
        for (int port = 0; port < 6; port++) {
            bool motor = s.Kind == Part.Drive && (s.MotorPorts & (1 << port)) != 0;
            if (!s.HasFitting(port) && !motor) continue;
            // A machine's socket fills the space between its casting and the shaft end.
            if (!s.Kind.IsRotor() && line.At(s.Position + Layout.Steps[port])?.Kind.IsRotor() != true) continue;
            float phase = s.Kind == Part.Shaft && port == s.Face ? s.OutputPhase : s.Phase;
            float angle = phase * Spin(port) * MathF.Tau;
            Matrix mount = Mount(s.Frame.LocalPort(port));
            bool shortInput = port != 5 && s.Kind.IsTable();
            if (shortInput) parts.Add(port == 4 ? new("OverheadBearing", Matrix.Identity) : new("TableBearing", mount));
            parts.Add(new(shortInput ? "TableStub" : "Axle", Matrix.CreateRotationZ(angle) * mount));
        }
    }

    static void ControlParts(Station s, bool icon, List<Pose> parts, float height) {
        if (s.Kind == Part.Pushrod) {
            parts.Add(new("Plunger",Move(0,.5f,.096f*(s.Pull-.5f))));
            return;
        }
        int ports = icon && s.Kind == Part.Cable ? 5 : s.CablePorts;
        for (int port=0; port<6; port++) {
            if ((ports & (1<<port)) == 0) continue;
            Matrix socket = Mount(s.Frame.LocalPort(port));
            parts.Add(new("Sheath",socket));
            parts.Add(new("FerruleSlide",Move(0,0,.187f-.063f*s.Pull)*socket));
        }
        if (s.Kind == Part.Cable || (!icon && s.ControlTarget == null)) return;
        int facing = s.ControlTarget == null ? 1 : s.Frame.LocalPort(s.ControlTarget.Face);
        int sign = facing == 3 ? -1 : 1;
        switch (s.Kind) {
            case Part.Probe:
                parts.Add(new("TripFlag", Move(0,.637f+.108f*s.Pull,-.091f)));
                // The roller rides on top of the stock. The shoulder pin stays fixed.
                float pitch = MathF.Asin((.70f - Layout.DeckHeight - .072f - height)/.79f);
                Matrix rocker = Matrix.CreateRotationX(pitch)*Move(0,.70f,.205f);
                parts.Add(new("Feeler",rocker));
                Matrix axle = sign < 0 ? Matrix.CreateRotationY(MathF.PI) : Matrix.Identity;
                parts.Add(new("Follower",axle*Move(sign*.29f,0,.79f)*rocker));
                break;
            case Part.Stop:
                float x = .274f*sign;
                parts.Add(new("Gantry",Move(x,.06f,0)));
                parts.Add(new("StopGuide",Move(x,.821f-.103f*s.BladeDrop,.98f)));
                parts.Add(new("StopSleeve",Move(x,.821f-.206f*s.BladeDrop,.98f)));
                parts.Add(new("Blade",Move(x,.768f-.306f*s.BladeDrop,.98f)));
                break;
            case Part.Fork:
                float angle = facing switch { 3 => MathF.PI, 4 => MathF.PI/2, 5 => -MathF.PI/2, _ => 0 };
                float gap = s.ControlTarget?.Coupling == Coupling.Neutral ? .041f : 0;
                parts.Add(new("Yoke",Move(.078f+gap,0,0)*Matrix.CreateRotationZ(angle)*Move(0,.5f,0)));
                break;
        }
    }

    static float Spin(int face) => face is 2 or 3 or 5 ? 1 : -1;
    static Matrix Mount(int port) {
        Matrix aim = port < 4 ? BasisFor(port) :
            Matrix.CreateRotationX(port == 4 ? -MathF.PI / 2 : MathF.PI / 2);
        return aim * Move(0,Layout.AxisHeight,0);
    }

    static void Web(Station s, List<Pose> parts) {
        // Each half-block of exposed straight web replaces exactly one half of a bend.
        // The back run goes the opposite way. Every extra cell adds 128 texels to the loop.
        Matrix flip = Matrix.CreateRotationX(MathF.PI);
        float Phase(float distance) {
            float p = s.Phase - (s.BeltParity + distance) / Layout.BeltLength;
            return p - MathF.Floor(p);
        }
        if (s.JoinedRear) {
            parts.Add(new("GreenReach", Move(0, .384f, -.5f), Phase(-.5f)));
            parts.Add(new("GreenReach", flip * Move(0, .384f, 0), Phase(1)));
        }
        else {
            parts.Add(new("GreenNose", flip * Move(0, .384f, 0), Phase(-1)));
            parts.Add(new("Tensioner", Matrix.CreateRotationX(s.Phase * MathF.Tau * 5) * Move(0, .384f, -.378874f)));
        }
        if (s.JoinedFront) {
            parts.Add(new("GreenReach", Move(0, .384f, 0), Phase(0)));
            parts.Add(new("GreenReach", flip * Move(0, .384f, .5f), Phase(.5f)));
        }
        else {
            parts.Add(new("GreenNose", Move(0, .384f, 0), Phase(0)));
            parts.Add(new("Tensioner", Matrix.CreateRotationX(s.Phase * MathF.Tau * 5) * Move(0, .384f, .378874f)));
        }
    }
    static Matrix BasisFor(int face) => WorkshopMeshes.Basis(face & 3);
}
