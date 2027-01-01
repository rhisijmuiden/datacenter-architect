using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.Tests;

/// <summary>Our own people clips: both builds have them all, and whatever someone's size, feet are on the floor and hands on the work.</summary>
public static partial class TestRunner
{
    static void PeopleAnimTests()
    {
        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        var clips = new[] { "Sit_Type", "Sit_Read", "Sit_Rest", "Sit_Talk", "Stand_Talk", "Stand_Sip", "Rack_Plug", "Rack_Reach", "Rack_Kneel", "Lift",
            "Carry_Idle", "Carry_Walk", "Push_Idle", "Push_Walk", "Reel_Idle", "Reel_Walk", "Ride" };
        int females = 0, males = 0, steps = 0, through = 0;
        float floor = 0, seat = 0, desk = 0, handle = 0, rack = 0, crate = 0, feetAfter = 0;
        for (var id = 0; id < 12; id++)
        {
            var f = People.Create(Role.Staff, Simulation.TeamEmpBase + id, StaffRole.Support);
            root.AddChild(f);
            if (f.Skel.GetBoneGlobalRest(f.Skel.FindBone("UpperLeg.L")).Origin.X < 0.11f) females++; else males++;
            foreach (var c in clips) Check(f.Anim.HasAnimation("own/" + c), $"person {id} has the clip {c}");
            Vector3 At(string bone) => f.Model.Transform * f.Skel.GetBoneGlobalPose(f.Skel.FindBone(bone)).Origin;
            void Run(PersonPose pose, float secs, float speed = 0, bool lifts = false, Action each = null)
            {
                var m = new Motion { Pose = pose, Speed = speed, Detail = true, Lifts = lifts };
                for (var t = 0f; t < secs; t += 1 / 30f) { f.Animate(1 / 30f, m); each?.Invoke(); }
            }
            void Feet(ref float worst) { foreach (var b in new[] { "Foot.L", "Foot.R" }) worst = Math.Max(worst, Math.Abs(At(b).Y - 0.022f)); }
            Run(PersonPose.Idle, 1);
            Run(PersonPose.Type, 1.5f);
            Run(PersonPose.Type, 6, each: () =>
            {
                Feet(ref floor);
                seat = Math.Max(seat, Math.Abs(At("UpperLeg.L").Y - (PersonFigure.SeatHeight + 0.085f)));
                // the left hand stays at the desk in both desk clips
                desk = Math.Max(desk, Math.Abs(At("Wrist.L").Y - 0.835f));
            });
            // getting up again: no bone stays behind in the chair
            Run(PersonPose.Idle, 2); Feet(ref feetAfter);
            Run(PersonPose.Push, 1, 1.2f);
            Run(PersonPose.Push, 2, 1.2f, each: () => { foreach (var b in new[] { "Wrist.L", "Wrist.R" }) handle = Math.Max(handle, At(b).DistanceTo(new Vector3(At(b).X, 1.0f, 0.345f))); });
            Run(PersonPose.Work, 1);
            Run(PersonPose.Work, 20, each: () => { foreach (var b in new[] { "Wrist.L", "Wrist.R" }) { rack = Math.Max(rack, At(b).Z); steps++; if (At(b).Z > 0.42f) through++; } });
            Run(PersonPose.Idle, 1);
            // nobody freezes after the first cycle of a clip: legs keep striding, however long the walk
            foreach (var (pose, speed) in new[] { (PersonPose.Walk, 1.3f), (PersonPose.Walk, 3.5f), (PersonPose.Carry, 1.2f), (PersonPose.Push, 1.2f), (PersonPose.Reel, 1.2f) })
            {
                Run(pose, 6, speed);
                float near = 9, far = -9;
                Run(pose, 1.5f, speed, each: () => { near = Math.Min(near, At("Foot.L").Z); far = Math.Max(far, At("Foot.L").Z); });
                Check(far - near > 0.3f, $"person {id} still takes steps after a while: {pose} at {speed} m/s ({far - near:0.00} m)");
            }
            Run(PersonPose.Idle, 1);
            // lifting starts at the floor and ends with the crate between the hands
            var box = f.GetNode<Node3D>("Crate"); box.Visible = true;
            Run(PersonPose.Carry, 0.3f, lifts: true); var low = box.Position.Y;
            Run(PersonPose.Carry, 2, lifts: true);
            Check(low < 0.2f && box.Position.Y > 0.9f, $"person {id} lifts the crate from the floor to the chest ({low:0.00} -> {box.Position.Y:0.00} m)");
            var mid = (At("Wrist.L") + At("Wrist.R")) / 2;
            crate = Math.Max(crate, new Vector2(box.Position.X - mid.X, box.Position.Z - mid.Z).Length());
        }
        Check(females > 0 && males > 0, $"both builds tested ({females} women, {males} men)");
        Check(floor < 0.06f, $"feet of people at a desk are on the floor (off by {floor:0.000} m)");
        Check(seat < 0.07f, $"people sit on the seat (off by {seat:0.000} m)");
        Check(desk < 0.06f, $"hands are at desk height (off by {desk:0.000} m)");
        Check(feetAfter < 0.06f, $"feet are back on the floor after getting up (off by {feetAfter:0.000} m)");
        Check(handle < 0.05f, $"hands hold the trolley handle (off by {handle:0.000} m)");
        // for a moment between two clips an arm may swing a little further
        Check(rack is > 0.3f and < 0.5f && through < steps / 20, $"hands reach the front of the rack and do not go through it ({rack:0.000} m, too far {through} of {steps})");
        Check(crate < 0.3f, $"the crate is between the hands ({crate:0.000} m)");
        root.Free();
    }
}
