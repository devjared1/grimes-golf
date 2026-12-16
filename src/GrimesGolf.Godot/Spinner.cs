using Godot;

namespace GrimesGolf.Game;

/// <summary>Turns its children slowly about its own Z: a windmill's sails (<see cref="PropLibrary"/>).</summary>
public partial class Spinner : Node3D
{
    /// <summary>Radians a second.</summary>
    public float Speed { get; set; } = 0.4f;

    public override void _Process(double delta) => RotateObjectLocal(Vector3.Back, Speed * (float)delta);
}
