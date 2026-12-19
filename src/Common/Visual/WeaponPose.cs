using Godot;

namespace Zero.Common.Visual;

/// <summary>Поза рук поверх локомоции DarkFantasyCharacters. Координаты скелета в см.</summary>
[Tool]
public partial class WeaponPose : SkeletonModifier3D
{
    public bool Upright { get; set; }
    public bool Crossbow { get; set; }
    private static readonly Vector3 Up = Vector3.Forward;
    private static readonly Vector3 Front = Vector3.Up;

    public override void _ProcessModificationWithDelta(double delta)
    {
        var s = GetSkeleton();
        var r = s.GetBoneGlobalPose(s.FindBone("Shoulder_R")).Origin;
        var l = s.GetBoneGlobalPose(s.FindBone("Shoulder_L")).Origin;
        var chest = (r + l) * 0.5f;
        if (Crossbow)
        {
            // Приклад у правого плеча, левая ладонь под цевьём.
            var forward = Front.Rotated(Up, 0.48f);
            var side = Up.Cross(forward);
            var grip = chest + new Vector3(-10, 23, 24);
            Reach(s, "R", grip - forward * 9.6f - side * 3.4f, new Basis(side, forward, -Up));
            Reach(s, "L", grip + forward * 25f + side * 10f + Up * 3f, new Basis(Up, -side, forward));
            Curl(s, false);
        }
        else
        {
            var forward = Front.Rotated(Up, -0.18f);
            var side = Up.Cross(forward);
            var wrist = new Basis(side, forward, -Up).Rotated(side, Mathf.DegToRad(Upright ? 8f : 27f));
            var target = chest + new Vector3(-32, 21, 34);
            // В приседе приподнять кисть, чтобы нижний конец посоха оставался над полом.
            if (Upright)
                target.Z = Mathf.Min(target.Z, -82f);
            Reach(s, "R", target, wrist);
        }
        Curl(s, true);
    }

    // Две кости постоянной длины. Локоть отводим вниз и наружу.
    private static void Reach(Skeleton3D s, string arm, Vector3 target, Basis wrist)
    {
        var shoulder = s.FindBone("Shoulder_" + arm);
        var elbow = s.FindBone("Elbow_" + arm);
        var hand = s.FindBone("Hand_" + arm);
        Vector3 Pos(int bone) => s.GetBoneGlobalPose(bone).Origin;
        var start = Pos(shoulder);
        var a = start.DistanceTo(Pos(elbow));
        var b = Pos(elbow).DistanceTo(Pos(hand));
        var axis = start.DirectionTo(target);
        var distance = Mathf.Clamp(start.DistanceTo(target), Mathf.Abs(a - b) + 0.01f, a + b - 0.01f);
        var along = (a * a - b * b + distance * distance) / (2 * distance);
        var pole = new Vector3(arm == "R" ? -0.55f : 0.55f, -0.3f, 1).Slide(axis).Normalized();
        var joint = start + axis * along + pole * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));

        void Aim(int bone, int child, Vector3 goal)
        {
            var pose = s.GetBoneGlobalPose(bone);
            var turn = new Quaternion(pose.Origin.DirectionTo(Pos(child)), pose.Origin.DirectionTo(goal));
            pose.Basis = new Basis(turn) * pose.Basis;
            s.SetBoneGlobalPose(bone, pose);
        }

        Aim(shoulder, elbow, joint);
        Aim(elbow, hand, start + axis * distance);
        s.SetBoneGlobalPose(hand, new Transform3D(wrist, Pos(hand)));
    }

    private int[]? _rightFingers;
    private int[]? _leftFingers;

    private void Curl(Skeleton3D s, bool right)
    {
        ref var fingers = ref (right ? ref _rightFingers : ref _leftFingers);
        if (fingers == null)
        {
            fingers = new int[6];
            for (var i = 0; i < fingers.Length; i++)
            {
                var prefix = i < 3 ? "Finger" : "IndexFinger";
                fingers[i] = s.FindBone($"{prefix}_0{i % 3 + 1}{(right ? "_1" : "")}");
            }
        }
        // Локальная Y каждой фаланги направлена к следующему суставу.
        for (var i = 0; i < fingers.Length; i += 3)
        {
            s.SetBonePoseRotation(fingers[i], new Quaternion(Vector3.Back, -1.02f));
            s.SetBonePoseRotation(fingers[i + 1], new Quaternion(Vector3.Back, -1.17f));
            s.SetBonePoseRotation(fingers[i + 2], new Quaternion(Vector3.Back, -0.85f));
        }
    }
}
