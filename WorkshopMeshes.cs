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
    static readonly BlockMesh[,] Bodies = new BlockMesh[Enum.GetValues<Part>().Length, 4];
    static readonly BlockMesh[] Icons = new BlockMesh[Enum.GetValues<Part>().Length];
    public static Texture2D Skin { get; private set; } = null!;
    public static BlockMesh Body(Part kind, int face) => Bodies[(int)kind, face];
    public static BlockMesh Icon(Part kind) => Icons[(int)kind];
    public static BlockMesh Get(string part) => Parts[part];
    public static Matrix Basis(int face) => Matrix.CreateRotationY(face * MathF.PI / 2);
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
    public static BlockMesh Lit(string name, Matrix transform, float phase = 0) {
        var mesh = Parts[name];
        if (Tracks.TryGetValue(name,out var strip)) {
            float shift = (1 - phase) * Layout.BeltLength * 64 / Skin.Width;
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
            for (int face = 0; face < 4; face++) {
                BlockMesh body = new();
                body.AppendBlockMesh(Lit(kind.ToString(), Basis(face)));
                body.TransformPositions(Basis(face) * Matrix.CreateTranslation(.5f, 0, .5f));
                Bodies[(int)kind, face] = body;
            }
            BlockMesh icon = new();
            icon.AppendBlockMesh(Lit(kind.ToString(), Matrix.Identity));
            var sample = new Station(default, kind, 0);
            var parts = new List<Pose>();
            Motion.PoseParts(sample, null, parts);
            foreach (var pose in parts) {
                BlockMesh moving = new();
                moving.AppendBlockMesh(Lit(pose.Name, pose.Matrix));
                moving.TransformPositions(pose.Matrix);
                icon.AppendBlockMesh(moving);
            }
            icon.TransformPositions(Matrix.CreateTranslation(0, kind.IsTable() ? -.265f : -.43f, 0));
            Icons[(int)kind] = icon;
        }
    }
}

internal readonly record struct Pose(string Name, Matrix Matrix);
internal static class Motion {
    static Matrix Move(float x, float y, float z) => Matrix.CreateTranslation(x, y, z);
    public static void PoseParts(Station s, WorkshopLine? line, List<Pose> parts) {
        parts.Clear();
        float a = s.Phase * MathF.Tau;
        switch (s.Kind) {
            case Part.Drive:
                parts.Add(new("Wheel", Matrix.CreateRotationZ(-a) * Move(0, .49f, .302f)));
                break;
            case Part.Shaft:
                parts.Add(new("Hub", Matrix.CreateRotationZ(a) * Move(0, .345f, 0)));
                break;
            case Part.Ram:
                // Eccentric pin drives a rigid .54 block link. Its lower bearing follows the slide.
                float offset = .135f * MathF.Sin(a);
                parts.Add(new("Cam", Matrix.CreateRotationX(a) * Move(0, .79f, 0)));
                parts.Add(new("Link", Matrix.CreateRotationX(MathF.Asin(offset / .54f)) *
                    Move(0, .79f + .135f * MathF.Cos(a), offset)));
                Matrix slide = Move(0, -.27f * s.Extension, 0);
                parts.Add(new("Slide", slide));
                var bed = line?.At(s.Forward);
                if (bed != null && line!.ToolAt(bed.Position) == s && !line.Conflicted(bed.Position)) {
                    if (bed.Kind.IsDie()) parts.Add(new("Press", slide));
                    if (bed.Kind == Part.Roller) parts.Add(new("Shuttle", Move(0, 0, .42f + .82f * s.Extension)));
                }
                break;
            default:
                if (s.Kind is Part.Belt or Part.Feeder) {
                    parts.Add(new(s.Kind == Part.Belt ? "GreenBelt" : "RubberBelt",Matrix.Identity));
                }
                else for (int j = -2; j <= 2; j++) {
                    if (Math.Abs(j) < 2 && (s.Kind.IsDie() || s.Kind == Part.Junction)) continue;
                    parts.Add(new("Drum", Matrix.CreateRotationX(2 * a + j * .9f) * Move(0, .385f, .195f * j)));
                }
                if (s.Kind == Part.Feeder) {
                    for (int sign = -1; sign <= 1; sign += 2)
                        parts.Add(new("Pinch", Matrix.CreateRotationY(sign * 2 * a) * Move(.219f * sign, .554f, -.254f)));
                }
                if (s.Kind == Part.Junction) {
                    parts.Add(new("Gate", Matrix.CreateRotationY(s.GateAngle) * Move(0, .432f, 0)));
                    parts.Add(new("Branch", BasisFor(s.Mirrored ? 3 : 1) * Move(0, .467f, 0)));
                }
                break;
        }
        if (line != null && s.Kind is Part.Shaft or Part.Drive) {
            for (int port = 0; port < 6; port++) {
                if (line.At(s.Position + Layout.Steps[port]) == null) continue;
                Matrix orient = port < 4 ? BasisFor(port - s.Face) : Matrix.CreateRotationX(port == 4 ? -MathF.PI/2 : MathF.PI/2);
                float y = port >= 4 ? .5f : .345f;
                parts.Add(new("Axle", Matrix.CreateRotationZ(a) * orient * Move(0, y, 0)));
            }
        }
    }
    static Matrix BasisFor(int face) => WorkshopMeshes.Basis(face & 3);
}
