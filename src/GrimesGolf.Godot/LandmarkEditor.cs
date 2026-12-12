using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// Development builds only (<c>--landmark-editor</c>): places a course's landmarks (<see cref="CourseLandmarks"/>)
/// without typing coordinates. Fly the camera over the course, pick a kind, click the ground: a named tree or a prop
/// stands there; a flower area, a stand, native grass or a clear ring is drawn a point at a time. Turn and nudge what's
/// selected, delete it, and save: it writes <c>tools/landmarks/&lt;id&gt;.json</c> in the checkout the game runs from
/// (which a development run reads in place of the copy in <c>course.json</c>, see <see cref="CoursePack.LandmarksSource"/>),
/// and builds the course again with it. What's placed is marked with lines over the ground, seen through everything.
/// </summary>
public partial class LandmarkEditor : Node3D
{
    private enum Mode { Select, Tree, Flowers, Stand, NativeGrass, Clear, Prop }

    private static readonly string[] Flowers = ["azalea", "dogwood", "bed"];
    private static readonly string[] BedColors = ["", "red", "yellow", "white", "purple", "orange", "pink"];

    /// <summary>The prop library's kinds as planned (docs/regional-scenery-plan.md, 2.2). No real names, logos or signs.</summary>
    private static readonly string[] PropKinds =
        ["grandstand", "grandstand-small", "grandstand-large", "tent", "leaderboard", "tv-tower", "rope-line", "lighthouse", "windmill", "covered-bridge", "clubhouse"];

    /// <summary>The species of the planned tree packs (1.2), for those not here yet: a landmark naming one draws the nearest there is until it is.</summary>
    private static readonly string[] PlannedSpecies =
    [
        "loblolly-pine", "shortleaf-pine", "redcedar", "sweetgum", "tulip-poplar", "water-oak", "white-oak",
        "live-oak", "sabal-palmetto", "slash-pine", "southern-magnolia", "bald-cypress", "wax-myrtle",
        "coconut-palm", "royal-palm", "banyan", "monkeypod", "ironwood",
        "sugar-maple", "red-oak", "white-pine", "hemlock", "paper-birch", "beech",
        "ponderosa-pine", "lodgepole-pine", "douglas-fir", "engelmann-spruce", "quaking-aspen", "cottonwood",
        "saguaro", "palo-verde", "mesquite", "ocotillo", "joshua-tree", "fan-palm",
        "monterey-cypress", "monterey-pine", "coast-live-oak", "eucalyptus", "redwood", "sitka-spruce",
        "black-spruce", "white-spruce", "tamarack", "balsam-poplar",
    ];

    private readonly CoursePack _pack;
    private readonly Course _course;
    private readonly GeoFrame _frame;
    private readonly CameraRig _camera;
    private readonly Action<CourseLandmarks> _apply;
    private readonly Action<bool> _shown;

    // What's being edited (the bridges and the first azalea beds are kept as they are).
    private readonly List<LandmarkTree> _trees;
    private readonly List<LandmarkArea> _areas;
    private readonly List<Polygon> _clear;
    private readonly List<LandmarkProp> _props;

    private readonly string[] _species;
    private readonly HashSet<string> _here;
    private Mode _mode = Mode.Tree;
    private int _speciesAt, _standAt, _flowerAt, _colorAt, _propAt;
    private (char Kind, int Index)? _selected;   // 't' tree, 'a' area, 'c' clear ring, 'p' prop
    private readonly List<P2> _ring = [];
    private bool _dirty, _active = true, _help = true;
    private string _status = "";

    // The flying camera.
    private Vector3 _eye;
    private float _yaw, _pitch, _speed = 30;
    private bool _looking;

    private ImmediateMesh _lines = null!;
    private CanvasLayer _layer = null!;
    private Label _panel = null!;

    public LandmarkEditor(CoursePack pack, Course course, GeoFrame frame, CameraRig camera, Transform3D start, Action<CourseLandmarks> apply, Action<bool> shown)
    {
        (_pack, _course, _frame, _camera, _apply, _shown) = (pack, course, frame, camera, apply, shown);
        var marks = course.Landmarks;
        (_trees, _areas, _clear, _props) = (marks.Trees.ToList(), marks.Areas.ToList(), marks.Clear.ToList(), marks.Props.ToList());
        _here = SpeciesHere();
        _species = _here.Order().Concat(PlannedSpecies.Where(s => !_here.Contains(s))).ToArray();
        _standAt = Math.Max(0, Array.IndexOf(_species, "sabal-palmetto"));
        _eye = start.Origin;
        var forward = -start.Basis.Z;
        _yaw = Mathf.Atan2(-forward.X, -forward.Z);
        _pitch = Mathf.Asin(Mathf.Clamp(forward.Y, -1, 1));
    }

    // Godot needs a parameterless constructor for scripts it may instantiate itself.
    public LandmarkEditor() : this(null!, null!, default, null!, Transform3D.Identity, _ => { }, _ => { }) { }

    /// <summary>Where saving writes: the checkout's <c>tools/landmarks</c> when run from one, else beside the course's folder.</summary>
    public string SavePath
    {
        get
        {
            if (!OS.HasFeature("template"))
            {
                string tools = Path.GetFullPath(ProjectSettings.GlobalizePath("res://../../tools/landmarks"));
                if (Directory.Exists(tools)) return Path.Combine(tools, _pack.Id + ".json");
            }
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_pack.Folder)) ?? ".", _pack.Id + ".landmarks.json");
        }
    }

    /// <summary>The ids of the species in the tree packs here.</summary>
    private static HashSet<string> SpeciesHere()
    {
        var ids = new HashSet<string>();
        string root = "res://" + TreePacks.Root;
        if (!DirAccess.DirExistsAbsolute(root)) return ids;
        foreach (string folder in DirAccess.GetDirectoriesAt(root).Select(d => root + d + "/").Append(root))
        {
            string file = folder + TreePacks.CatalogFile;
            if (Godot.FileAccess.FileExists(file) && TreeCatalog.Parse(Godot.FileAccess.GetFileAsString(file)) is { } catalog)
                foreach (var s in catalog.Species) ids.Add(s.Id);
        }
        return ids;
    }

    public override void _Ready()
    {
        _lines = new ImmediateMesh();
        AddChild(new MeshInstance3D
        {
            Mesh = _lines,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                NoDepthTest = true,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            },
        });
        _layer = new CanvasLayer { Layer = 50 };
        AddChild(_layer);
        var box = new PanelContainer { Position = new Vector2(16, 16), MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0.05f, 0.06f, 0.07f, 0.82f), 8, 0, 12));
        _panel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddThemeFontOverride("font", UiTheme.Regular);
        _panel.AddThemeFontSizeOverride("font_size", 13);
        _panel.AddThemeColorOverride("font_color", UiTheme.Ink);
        box.AddChild(_panel);
        _layer.AddChild(box);
        _status = $"Saves to {SavePath}";
        GD.Print($"Landmark editor: {_pack.Id}; saves to {SavePath}");
        _shown(true);
        Redraw();
    }

    // ---- input ---------------------------------------------------------------------------------------

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.F8 })
        {
            _active = !_active;
            _layer.Visible = Visible = _active;
            if (!_active) _camera.Held = null;
            _shown(_active);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!_active) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } right:
                _looking = right.Pressed;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                _speed = Mathf.Min(_speed * 1.25f, 400);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                _speed = Mathf.Max(_speed / 1.25f, 2);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click:
                Click(click.Position, click.CtrlPressed);
                break;
            case InputEventMouseMotion motion when _looking:
                _yaw -= motion.Relative.X * 0.004f;
                _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * 0.004f, -1.5f, 1.2f);
                break;
            case InputEventKey { Pressed: true } key:
                OnKey(key);
                break;
        }
        // (Everything else, the game's own keys and clicks included, waits while the editor is open.)
        if (e is InputEventKey or InputEventMouseButton or InputEventMouseMotion) GetViewport().SetInputAsHandled();
    }

    private void OnKey(InputEventKey key)
    {
        bool shift = key.ShiftPressed, ctrl = key.CtrlPressed;
        float nudge = shift ? 0.1f : 0.5f;
        switch (key.Keycode)
        {
            case >= Godot.Key.Key1 and <= Godot.Key.Key7 when !ctrl:
                _mode = (Mode)(key.Keycode - Godot.Key.Key1);
                _ring.Clear();
                break;
            case Godot.Key.Bracketleft: Cycle(-1); break;
            case Godot.Key.Bracketright: Cycle(1); break;
            case Godot.Key.C when _mode == Mode.Flowers: _colorAt = (_colorAt + 1) % BedColors.Length; break;
            case Godot.Key.Enter or Godot.Key.KpEnter: CloseRing(); break;
            case Godot.Key.Backspace when _ring.Count > 0: _ring.RemoveAt(_ring.Count - 1); break;
            case Godot.Key.Escape: if (_ring.Count > 0) _ring.Clear(); else _selected = null; break;
            case Godot.Key.Delete or Godot.Key.X when !ctrl: Delete(); break;
            case Godot.Key.Up: Move(new P2(nudge, 0)); break;      // north
            case Godot.Key.Down: Move(new P2(-nudge, 0)); break;
            case Godot.Key.Right: Move(new P2(0, nudge)); break;   // east
            case Godot.Key.Left: Move(new P2(0, -nudge)); break;
            case Godot.Key.R: Turn(shift ? -15 : 15); break;
            case Godot.Key.T: Turn(shift ? -1 : 1); break;
            case Godot.Key.Equal or Godot.Key.KpAdd: Grow(shift ? 0.2 : 1); break;
            case Godot.Key.Minus or Godot.Key.KpSubtract: Grow(shift ? -0.2 : -1); break;
            case Godot.Key.L: Lean(shift ? -2.5 : 2.5); break;
            case Godot.Key.Period: Count(shift ? 10 : 1); break;
            case Godot.Key.Comma: Count(shift ? -10 : -1); break;
            case Godot.Key.S when ctrl: Save(); break;
            case Godot.Key.F5: Apply(); break;
            case Godot.Key.H: _help = !_help; break;
        }
        Redraw();
    }

    public override void _Process(double delta)
    {
        if (!_active) return;
        float dt = (float)delta;
        var forward = new Vector3(-Mathf.Sin(_yaw), 0, -Mathf.Cos(_yaw));
        var right = new Vector3(-forward.Z, 0, forward.X);
        var move = Vector3.Zero;
        // (No modifiers held: Ctrl+S saves, not flies backward.)
        if (!Input.IsKeyPressed(Godot.Key.Ctrl))
        {
            if (Input.IsKeyPressed(Godot.Key.W)) move += forward;
            if (Input.IsKeyPressed(Godot.Key.S)) move -= forward;
            if (Input.IsKeyPressed(Godot.Key.D)) move += right;
            if (Input.IsKeyPressed(Godot.Key.A)) move -= right;
            if (Input.IsKeyPressed(Godot.Key.E)) move += Vector3.Up;
            if (Input.IsKeyPressed(Godot.Key.Q)) move -= Vector3.Up;
        }
        if (move != Vector3.Zero)
            _eye += move.Normalized() * _speed * (Input.IsKeyPressed(Godot.Key.Shift) ? 3 : 1) * dt;
        _eye.Y = Mathf.Max(_eye.Y, Ground(new P2(-_eye.Z, _eye.X)) + 1.5f);
        var basis = new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, _pitch);
        _camera.Held = new Transform3D(basis, _eye);
        // (The marks keep a width on screen: drawn again once the camera has come nearer or gone further.)
        if (_eye.DistanceTo(_drawnFrom) > Mathf.Max(3, _drawnFrom.Y * 0.1f)) Redraw();
    }

    private Vector3 _drawnFrom;

    // ---- placing ---------------------------------------------------------------------------------------

    private float Ground(P2 p) => (float)(_course.Terrain?.HeightAt(p) ?? 0);

    /// <summary>Where a ray from the camera through a point of the screen meets the ground (null: the sky).</summary>
    private P2? GroundUnder(Vector2 screen)
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null) return null;
        var origin = camera.ProjectRayOrigin(screen);
        var ray = camera.ProjectRayNormal(screen);
        float Above(float t) { var v = origin + ray * t; return v.Y - Ground(new P2(-v.Z, v.X)); }
        float last = 0;
        for (float t = 1; t < 5000; t += Mathf.Max(1, t * 0.01f))
        {
            if (Above(t) > 0) { last = t; continue; }
            float lo = last, hi = t;
            for (int i = 0; i < 20; i++) { float mid = (lo + hi) / 2; if (Above(mid) > 0) lo = mid; else hi = mid; }
            var hit = origin + ray * hi;
            return new P2(-hit.Z, hit.X);
        }
        return null;
    }

    private void Click(Vector2 screen, bool ctrl)
    {
        if (GroundUnder(screen) is not { } at) { _status = "That's sky: click the ground."; Redraw(); return; }
        if (ctrl || _mode == Mode.Select) { Select(at); Redraw(); return; }
        switch (_mode)
        {
            case Mode.Tree:
                string species = _species[_speciesAt];
                _trees.Add(new LandmarkTree(species, at, LandmarkSpecies.Height(species)));
                _selected = ('t', _trees.Count - 1);
                Changed($"A {species} at {Where(at)}.");
                break;
            case Mode.Prop:
                _props.Add(new LandmarkProp(PropKinds[_propAt], at, 0));
                _selected = ('p', _props.Count - 1);
                Changed($"A {PropKinds[_propAt]} at {Where(at)}.");
                break;
            default:
                _ring.Add(at);
                _status = $"{_ring.Count} point{(_ring.Count == 1 ? "" : "s")}: Enter closes the ring.";
                break;
        }
        Redraw();
    }

    private void CloseRing()
    {
        if (_ring.Count < 3) { _status = "A ring needs three points or more."; return; }
        var ring = new Polygon(_ring.ToList());
        _ring.Clear();
        switch (_mode)
        {
            case Mode.Clear:
                _clear.Add(ring);
                _selected = ('c', _clear.Count - 1);
                break;
            case Mode.Flowers:
                string flower = Flowers[_flowerAt];
                _areas.Add(new LandmarkArea(LandmarkAreaKind.Flowers, ring) { Flower = flower, Color = flower == "bed" && BedColors[_colorAt] is { Length: > 0 } c ? c : null });
                _selected = ('a', _areas.Count - 1);
                break;
            case Mode.Stand:
                _areas.Add(new LandmarkArea(LandmarkAreaKind.Stand, ring) { Species = _species[_standAt] });
                _selected = ('a', _areas.Count - 1);
                break;
            case Mode.NativeGrass:
                _areas.Add(new LandmarkArea(LandmarkAreaKind.NativeGrass, ring));
                _selected = ('a', _areas.Count - 1);
                break;
            default:
                return;
        }
        Changed($"{Describe(_selected)}: {ring.Area:0} m².");
    }

    /// <summary>Selects what's at a point: the nearest tree or prop within 6 wu, else the smallest ring around it.</summary>
    private void Select(P2 at)
    {
        var points = _trees.Select((t, i) => (Kind: 't', i, d: t.At.DistanceTo(at)))
            .Concat(_props.Select((p, i) => (Kind: 'p', i, d: p.At.DistanceTo(at)))).Where(x => x.d < 6).OrderBy(x => x.d).ToList();
        if (points.Count > 0) { _selected = (points[0].Kind, points[0].i); }
        else
        {
            var rings = _areas.Select((a, i) => (Kind: 'a', i, ring: a.Ring)).Concat(_clear.Select((r, i) => (Kind: 'c', i, ring: r)))
                .Where(x => x.ring.Contains(at)).OrderBy(x => x.ring.Area).ToList();
            _selected = rings.Count > 0 ? (rings[0].Kind, rings[0].i) : null;
        }
        _status = _selected == null ? "Nothing there." : $"Selected: {Describe(_selected)}.";
    }

    private void Cycle(int step)
    {
        static int Next(int at, int step, int count) => ((at + step) % count + count) % count;
        // With a tree or stand selected, [ and ] change its species; otherwise what the next one will be.
        if (_selected is ('t', var t))
        {
            int at = Next(Math.Max(0, Array.IndexOf(_species, _trees[t].Species)), step, _species.Length);
            _trees[t] = _trees[t] with { Species = _species[at], Height = LandmarkSpecies.Height(_species[at]), Crown = null, Conifer = null };
            _speciesAt = at;
            Changed($"Now a {_species[at]}.");
            return;
        }
        if (_selected is ('a', var a) && _areas[a].Kind == LandmarkAreaKind.Stand)
        {
            int at = Next(Math.Max(0, Array.IndexOf(_species, _areas[a].Species)), step, _species.Length);
            _areas[a] = _areas[a] with { Species = _species[at] };
            _standAt = at;
            Changed($"A stand of {_species[at]}.");
            return;
        }
        if (_selected is ('p', var p))
        {
            int at = Next(Math.Max(0, Array.IndexOf(PropKinds, _props[p].Kind)), step, PropKinds.Length);
            _props[p] = _props[p] with { Kind = PropKinds[at] };
            _propAt = at;
            Changed($"Now a {PropKinds[at]}.");
            return;
        }
        switch (_mode)
        {
            case Mode.Tree: _speciesAt = Next(_speciesAt, step, _species.Length); break;
            case Mode.Stand: _standAt = Next(_standAt, step, _species.Length); break;
            case Mode.Flowers: _flowerAt = Next(_flowerAt, step, Flowers.Length); break;
            case Mode.Prop: _propAt = Next(_propAt, step, PropKinds.Length); break;
        }
    }

    private static Polygon Shift(Polygon ring, P2 by) => new(ring.Points.Select(q => q + by).ToList());

    private void Move(P2 by)
    {
        switch (_selected)
        {
            case ('t', var i): _trees[i] = _trees[i] with { At = _trees[i].At + by }; break;
            case ('p', var i): _props[i] = _props[i] with { At = _props[i].At + by }; break;
            case ('a', var i): _areas[i] = _areas[i] with { Ring = Shift(_areas[i].Ring, by) }; break;
            case ('c', var i): _clear[i] = Shift(_clear[i], by); break;
            default: return;
        }
        Changed("Moved.");
    }

    private static double Bearing(double d) => ((d % 360) + 360) % 360;

    private void Turn(double degrees)
    {
        switch (_selected)
        {
            case ('t', var i): _trees[i] = _trees[i] with { Facing = Bearing(_trees[i].Facing + degrees) }; break;
            case ('p', var i): _props[i] = _props[i] with { Facing = Bearing(_props[i].Facing + degrees) }; break;
            default: return;
        }
        Changed("Turned.");
    }

    private void Grow(double by)
    {
        switch (_selected)
        {
            case ('t', var i): _trees[i] = _trees[i] with { Height = Math.Clamp(_trees[i].Height + by, 1, 120) }; break;
            case ('a', var i) when _areas[i].Kind != LandmarkAreaKind.Flowers:
                double tall = _areas[i].Height ?? (_areas[i].Kind == LandmarkAreaKind.Stand ? LandmarkSpecies.Height(_areas[i].Species!) : 0.9);
                _areas[i] = _areas[i] with { Height = Math.Clamp(tall + by * (_areas[i].Kind == LandmarkAreaKind.Stand ? 1 : 0.1), 0.2, 120) };
                break;
            case ('p', var i): _props[i] = _props[i] with { Seats = Math.Max(0, (_props[i].Seats ?? 0) + (int)Math.Round(by * 50)) }; break;
            default: return;
        }
        Changed("Resized.");
    }

    private void Lean(double by)
    {
        if (_selected is not ('t', var i)) return;
        _trees[i] = _trees[i] with { Lean = Math.Clamp(_trees[i].Lean + by, 0, 45) };
        Changed("Leaned.");
    }

    private void Count(int by)
    {
        if (_selected is ('p', var p)) { _props[p] = _props[p] with { Crowd = !_props[p].Crowd }; Changed(_props[p].Crowd ? "With a crowd." : "No crowd."); return; }
        if (_selected is not ('a', var i)) return;
        int n = Math.Max(0, (_areas[i].Count ?? 0) + by);
        _areas[i] = _areas[i] with { Count = n == 0 ? null : n };
        Changed(n == 0 ? "As many as fill it." : $"{n} in it.");
    }

    private void Delete()
    {
        if (_ring.Count > 0) { _ring.Clear(); return; }
        switch (_selected)
        {
            case ('t', var i): _trees.RemoveAt(i); break;
            case ('p', var i): _props.RemoveAt(i); break;
            case ('a', var i): _areas.RemoveAt(i); break;
            case ('c', var i): _clear.RemoveAt(i); break;
            default: return;
        }
        _selected = null;
        Changed("Deleted.");
    }

    private void Changed(string status)
    {
        _dirty = true;
        _status = status;
    }

    private CourseLandmarks Landmarks => new(_course.Landmarks.StoneBridges, _course.Landmarks.AzaleaBeds)
    {
        Trees = _trees.ToList(), Areas = _areas.ToList(), Clear = _clear.ToList(), Props = _props.ToList(),
    };

    private void Save()
    {
        string path = SavePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string? old = File.Exists(path) ? File.ReadAllText(path) : null;
            File.WriteAllText(path, Landmarks.ToJson(_frame, old) + "\n");
            _status = $"Saved {path}";
            GD.Print($"Landmark editor: saved {path}");
            Apply();
            _status = $"Saved {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status = $"Couldn't save {path}: {ex.Message}";
            GD.PrintErr(_status);
        }
    }

    /// <summary>Builds the course again with the landmarks as they are now (a few seconds on a big course).</summary>
    private void Apply()
    {
        _apply(Landmarks);
        _dirty = false;
        _status = "Built with these landmarks.";
    }

    // ---- drawing ---------------------------------------------------------------------------------------

    private string Where(P2 p) => $"{_frame.Lat(p):0.000000}, {_frame.Lon(p):0.000000}";

    private string Describe((char Kind, int Index)? item) => item switch
    {
        ('t', var i) => $"{_trees[i].Species}, {_trees[i].Height:0.#} m, facing {_trees[i].Facing:0}°, leaning {_trees[i].Lean:0.#}°",
        ('p', var i) => $"{_props[i].Kind}, facing {_props[i].Facing:0}°{(_props[i].Seats is { } s ? $", {s} seats" : "")}{(_props[i].Crowd ? ", crowd" : "")}",
        ('a', var i) => _areas[i].Kind switch
        {
            LandmarkAreaKind.Stand => $"stand of {_areas[i].Species}",
            LandmarkAreaKind.NativeGrass => "native grass",
            _ => $"{_areas[i].Flower}{(_areas[i].Color is { } c ? $" ({c})" : "")} flowers",
        } + (_areas[i].Count is { } n ? $", {n} in it" : "") + (_areas[i].Height is { } h ? $", {h:0.#} m" : ""),
        ('c', _) => "clear ring",
        _ => "nothing",
    };

    private string Choice => _mode switch
    {
        Mode.Tree => _species[_speciesAt] + (_here.Contains(_species[_speciesAt]) ? "" : "  (no pack here has it yet: nearest drawn)"),
        Mode.Stand => _species[_standAt] + (_here.Contains(_species[_standAt]) ? "" : "  (not here yet: nearest drawn)"),
        Mode.Flowers => Flowers[_flowerAt] + (Flowers[_flowerAt] == "bed" ? $"  color: {(BedColors[_colorAt] is { Length: > 0 } c ? c : "mixed")} (C)" : ""),
        Mode.Prop => PropKinds[_propAt],
        _ => "",
    };

    private void Redraw()
    {
        if (_panel == null) return;
        _panel.Text =
            $"LANDMARK EDITOR  ·  {_pack.Name}{(_dirty ? "  ·  not saved" : "")}\n" +
            $"Mode: {_mode}   {Choice}\n" +
            $"Selected: {Describe(_selected)}\n" +
            $"{_trees.Count} trees · {_areas.Count} areas · {_clear.Count} clear rings · {_props.Count} props\n" +
            (_help ? "\n" +
            "1 select  2 tree  3 flowers  4 stand  5 native grass  6 clear ring  7 prop\n" +
            "[ ]  species / kind (of the selected one, else the next)   C  bed color\n" +
            "Click  place / add a ring point   Enter  close ring   Backspace  undo point\n" +
            "Ctrl+click  select   Esc  drop ring / deselect   Del or X  delete\n" +
            "Arrows  nudge N/S/E/W 0.5 m (Shift 0.1)   R  turn 15° (Shift back)   T  turn 1°\n" +
            "+ -  height / seats   L  lean (Shift less)   . ,  count (Shift ×10; prop: crowd)\n" +
            "WASD  fly   Q E  down / up   right-drag  look   wheel  speed   Shift  faster\n" +
            "Ctrl+S  save and rebuild   F5  rebuild   F8  editor on / off   H  hide these keys\n" : "H  show the keys\n") +
            $"\n{_status}";

        _lines.ClearSurfaces();
        _lines.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        bool any = false;
        // Each line a ribbon as wide as a few pixels from where the camera is: flat along the ground, crossed upright.
        var eye = _drawnFrom = _eye;
        void Quad(Vector3 a, Vector3 b, Vector3 across, Color c)
        {
            foreach (var v in new[] { a - across, b - across, b + across, a - across, b + across, a + across })
            {
                _lines.SurfaceSetColor(c);
                _lines.SurfaceAddVertex(v);
            }
            any = true;
        }
        void Line(Vector3 a, Vector3 b, Color c)
        {
            float half = Mathf.Clamp(((a + b) / 2).DistanceTo(eye) * 0.0018f, 0.06f, 1.2f);
            var along = b - a;
            var flat = new Vector3(-along.Z, 0, along.X);
            if (flat.LengthSquared() > 1e-6f) Quad(a, b, flat.Normalized() * half, c);
            else { Quad(a, b, Vector3.Right * half, c); Quad(a, b, Vector3.Back * half, c); }
        }
        Vector3 On(P2 p, float up = 0.4f) => Scenery.ToGodot(p, Ground(p) + up);
        void Path(IReadOnlyList<P2> points, bool closed, Color c)
        {
            for (int i = 0; i + (closed ? 0 : 1) < points.Count; i++)
            {
                P2 a = points[i], b = points[(i + 1) % points.Count];
                int steps = Math.Max(1, (int)(a.DistanceTo(b) / 2));
                for (int k = 0; k < steps; k++) Line(On(a + (b - a) * ((double)k / steps)), On(a + (b - a) * ((double)(k + 1) / steps)), c);
            }
        }
        void Circle(P2 at, double r, Color c) =>
            Path(Enumerable.Range(0, 24).Select(k => at + new P2(Math.Cos(k * Math.PI / 12) * r, Math.Sin(k * Math.PI / 12) * r)).ToList(), true, c);
        P2 Ahead(P2 at, double bearing, double d) => at + new P2(Math.Cos(Mathf.DegToRad((float)bearing)) * d, Math.Sin(Mathf.DegToRad((float)bearing)) * d);
        var picked = new Color(1, 0.95f, 0.2f);

        foreach (var bed in _course.Landmarks.AzaleaBeds) Path(bed.Points, true, new Color(0.95f, 0.45f, 0.7f, 0.6f));
        for (int i = 0; i < _trees.Count; i++)
        {
            var t = _trees[i];
            var c = _selected == ('t', i) ? picked : new Color(0.3f, 1, 0.4f);
            Line(On(t.At, 0), On(t.At, (float)t.Height), c);
            Circle(t.At, t.CrownRadius, c);
            Line(On(t.At), On(Ahead(t.At, t.Facing, t.CrownRadius + 1)), c);
        }
        for (int i = 0; i < _props.Count; i++)
        {
            var p = _props[i];
            var c = _selected == ('p', i) ? picked : new Color(1, 0.6f, 0.15f);
            var corners = new[] { (-3, -2), (3, -2), (3, 2), (-3, 2) }.Select(k => Ahead(Ahead(p.At, p.Facing, k.Item2), p.Facing + 90, k.Item1)).ToList();
            Path(corners, true, c);
            Line(On(p.At), On(Ahead(p.At, p.Facing, 6)), c);
            Line(On(p.At, 0), On(p.At, 5), c);
        }
        for (int i = 0; i < _areas.Count; i++)
        {
            var a = _areas[i];
            var c = _selected == ('a', i) ? picked : a.Kind switch
            {
                LandmarkAreaKind.Stand => new Color(0.1f, 0.7f, 0.3f),
                LandmarkAreaKind.NativeGrass => new Color(0.85f, 0.75f, 0.45f),
                _ => new Color(1, 0.5f, 0.85f),
            };
            Path(a.Ring.Points, true, c);
        }
        for (int i = 0; i < _clear.Count; i++) Path(_clear[i].Points, true, _selected == ('c', i) ? picked : new Color(1, 0.25f, 0.2f));
        if (_ring.Count > 0)
        {
            Path(_ring, false, Colors.White);
            foreach (var p in _ring) Line(On(p, 0), On(p, 2.5f), Colors.White);
        }
        if (!any) Line(Vector3.Zero, Vector3.Zero, Colors.Transparent);   // (a surface needs a vertex)
        _lines.SurfaceEnd();
    }
}
