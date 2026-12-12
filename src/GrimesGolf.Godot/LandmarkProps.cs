using Godot;
using GrimesGolf.Core.Course;

namespace GrimesGolf.Game;

/// <summary>
/// The course's props (<see cref="CourseLandmarks.Props"/>: grandstands, tents, leaderboards…), from the shared
/// prop library. Called once when the course is built, from <see cref="Landmarks.Add"/>.
/// <para>
/// Not drawn yet: the prop pack and its crowds are step L2 of docs/regional-scenery-plan.md. Each prop is already read
/// (kind, place, facing, seats, crowd) and placed by the landmark editor, which marks them while it's open.
/// </para>
/// </summary>
public static class LandmarkProps
{
    public static void Add(Node3D parent, Course course, Func<P2, float> groundAt)
    {
        // L2 fills this in: one model per course.Landmarks.Props entry, stood on groundAt(prop.At), turned to prop.Facing
        // (a compass bearing: north is Godot's -Z, east +X).
    }
}
