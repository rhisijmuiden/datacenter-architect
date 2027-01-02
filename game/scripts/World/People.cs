using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>What a figure is doing; picks the animation and how the arms and legs are held.</summary>
public enum PersonPose { Idle, Walk, Work, Carry, Push, Reel, Ride, Sit, Type, Talk, Sip }

/// <summary>Everything the figure needs for one animation step besides the pose.</summary>
public struct Motion
{
    public PersonPose Pose;
    /// <summary>Ground speed in metres per second (smoothed), for the stride.</summary>
    public float Speed;
    /// <summary>Head turned this far from straight ahead (radians, + is to the figure's left).</summary>
    public float HeadYaw;
    /// <summary>0..1: the right hand is held up to a badge reader.</summary>
    public float Badge;
    /// <summary>Near the camera: head, hands and gestures are posed too (skipped for far figures).</summary>
    public bool Detail;
    /// <summary>The chair stands this far forward, pulled up to its desk (metres).</summary>
    public float Scoot;
    /// <summary>A load is picked up and put down with the whole body (slow game speed, close by); otherwise it is just there.</summary>
    public bool Lifts;
}

/// <summary>
/// A person made from a rigged, animated CC0 model (Quaternius "Ultimate Modular Men/Women", see
/// assets/models/CREDITS.md). Heads can come from another outfit of the same build, and clothes, skin and hair
/// are recoloured per person, so a crowd never looks cloned. Standing, walking and jogging are clips of the model;
/// sitting, typing, talking, coffee, lifting, carrying, pushing, the cable reel, rack work and cycling are our own clips,
/// made in Blender (tools/models/blender/people_anims.py, people/anims_male|female.glb). The animation player is advanced
/// by hand: the stride follows the ground speed (walk, brisk walk, jog) so feet do not slide, clips cross-fade, loads
/// stay between the hands, and close by the hands are put exactly on the desk, handle or rack whatever the person's size.
/// </summary>
public partial class PersonFigure : Node3D
{
    public AnimationPlayer Anim;
    public Skeleton3D Skel;
    public Node3D Model;
    /// <summary>The toolbox in the right hand (fixed to the wrist bone), or null.</summary>
    public Node3D Tool;
    /// <summary>Height of the tool's handle when it stands on the floor; 0 = it stays in the hand at work.</summary>
    public float ToolStands;
    /// <summary>The coffee mug, shown on a coffee break.</summary>
    public Node3D Mug;
    /// <summary>Height of the palms in the T-pose of the model.</summary>
    public float PalmY = 1.43f;
    int _uaL = -1, _uaR = -1, _laL = -1, _laR = -1, _haL = -1, _haR = -1, _head = -1, _neck = -1;
    string _current = "";
    /// <summary>Seconds left until a new clip has fully taken over.</summary>
    float _settle;
    bool _strict;
    float _phase, _idleSwap, _scoot, _lift, _lower;
    PersonPose _pose;
    bool _toolAway;
    Node3D _crate, _reelP, _reelF;
    /// <summary>Ground speed of the clips at normal playback (metres per second), from the leg length in <see cref="Bind"/>.</summary>
    float _walkSpeed = 1.3f, _runSpeed = 3.6f;
    int _seed;

    /// <summary>Seat height of the chairs people sit on (metres); the sitting clips are made for it.</summary>
    public const float SeatHeight = 0.47f;
    /// <summary>Above this ground speed the figure jogs instead of walking.</summary>
    public const float JogFrom = 2.7f;
    /// <summary>The usual size of a person against the model; the clips put hands and feet in the right place for it.</summary>
    public const float Size = 0.94f;
    /// <summary>Seconds a crate takes from the floor to the chest.</summary>
    public const float LiftTime = 1.05f;
    const float LiftRate = 1.5f / LiftTime;

    static readonly Dictionary<bool, AnimationLibrary> Own = new();
    static readonly string[] Loops = { "Idle", "Idle_Neutral", "Walk", "Run" };

    /// <summary>Our own clips for a build, shared by everyone (library "own").</summary>
    static AnimationLibrary OwnClips(bool female)
    {
        if (Own.TryGetValue(female, out var lib)) return lib;
        var path = $"res://assets/models/people/anims_{(female ? "female" : "male")}.glb";
        var scene = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path)?.Instantiate<Node3D>() : null;
        if (scene?.FindChild("AnimationPlayer", true, false) is AnimationPlayer ap)
        {
            lib = new AnimationLibrary();
            foreach (var name in ap.GetAnimationList())
            {
                var clip = ap.GetAnimation(name);
                clip.LoopMode = name == "Lift" ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
                lib.AddAnimation(name, clip);
            }
        }
        scene?.Free();
        return Own[female] = lib;
    }

    internal void Bind(Node3D model, int seed, bool female)
    {
        Model = model;
        _seed = seed;
        _idleSwap = 4 + seed % 7;
        Skel = model.FindChild("Skeleton3D", true, false) as Skeleton3D;
        Anim = model.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        if (Anim != null)
        {
            Anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            // the model's own clips come in without a loop: legs would freeze after one cycle while the person glides on
            foreach (var n in Loops)
                if (Anim.HasAnimation(n) && Anim.GetAnimation(n) is { LoopMode: Animation.LoopModeEnum.None } a) a.LoopMode = Animation.LoopModeEnum.Linear;
            if (OwnClips(female) is { } own) Anim.AddAnimationLibrary("own", own);
        }
        if (Skel == null) return;
        _uaL = Skel.FindBone("UpperArm.L"); _uaR = Skel.FindBone("UpperArm.R");
        _laL = Skel.FindBone("LowerArm.L"); _laR = Skel.FindBone("LowerArm.R");
        _haL = Skel.FindBone("Wrist.L"); _haR = Skel.FindBone("Wrist.R");
        _head = Skel.FindBone("Head"); _neck = Skel.FindBone("Neck");
        var leg = Skel.FindBone("UpperLeg.L");
        if (leg < 0) return;
        // ground speed of a clip = stride (about 1.6 leg lengths walking, 2.6 jogging) per cycle
        var hip = Skel.GetBoneGlobalRest(leg).Origin.Y * model.Scale.Y;
        float Len(string clip) => Anim != null && Anim.HasAnimation(clip) ? (float)Anim.GetAnimation(clip).Length : 0;
        if (Len("Walk") > 0.3f) _walkSpeed = 1.6f * hip / Len("Walk");
        if (Len("Run") > 0.3f) _runSpeed = 2.6f * hip / Len("Run");
    }

    /// <summary>People do not do the same thing for hours: a slot number that changes every <paramref name="secs"/> or so, at another moment for everyone.</summary>
    int Spell(float secs) => (int)((_phase + _seed * 3.1f % secs) / secs) + _seed;

    /// <summary>The clip for what someone is doing.</summary>
    string Clip(in Motion m, bool moving, float dt, out float rate, out float blend)
    {
        rate = 1; blend = 0.45f;
        if (moving)
        {
            // jog when the crews are in a hurry (fast game speeds); a loaded or pushing walker never runs
            var jog = m.Speed > JogFrom && m.Pose == PersonPose.Walk;
            rate = Mathf.Clamp(m.Speed / (jog ? _runSpeed : _walkSpeed), 0.55f, jog ? 2.4f : 2.1f);
            blend = 0.35f;
            return m.Pose switch
            {
                PersonPose.Carry => "own/Carry_Walk", PersonPose.Push => "own/Push_Walk", PersonPose.Reel => "own/Reel_Walk",
                _ => jog ? "Run" : "Walk",
            };
        }
        // everyone keeps a slightly different rhythm
        rate = 0.92f + 0.16f * (_seed * 29 % 50) / 50f;
        switch (m.Pose)
        {
            case PersonPose.Carry: return "own/Carry_Idle";
            case PersonPose.Push: return "own/Push_Idle";
            case PersonPose.Reel: return "own/Reel_Idle";
            case PersonPose.Ride: return "own/Ride";
            case PersonPose.Sip: return "own/Stand_Sip";
            case PersonPose.Type: blend = 0.6f; return Spell(16) % 4 == 3 ? "own/Sit_Read" : "own/Sit_Type";
            case PersonPose.Sit: blend = 0.6f; return Spell(8) % 2 == 0 ? "own/Sit_Talk" : "own/Sit_Rest";
            case PersonPose.Work: blend = 0.6f; return (Spell(16) % 3) switch { 0 => "own/Rack_Plug", 1 => "own/Rack_Kneel", _ => "own/Rack_Reach" };
            case PersonPose.Talk when Spell(8) % 2 == 0: return "own/Stand_Talk";
        }
        // standing people (and whoever listens) shift their weight now and then between the two idle clips
        rate = 1; blend = 0.6f;
        _idleSwap -= dt;
        var lively = _current == "Idle";
        if (_idleSwap <= 0) { lively = !lively; _idleSwap = 5 + (_seed * 7 + (int)_phase) % 9; }
        return lively || _current is not ("Idle" or "Idle_Neutral") && _seed % 2 == 0 ? "Idle" : "Idle_Neutral";
    }

    /// <summary>Advance the animation by <paramref name="dt"/> (seconds) and pose the limbs for the motion.</summary>
    public void Animate(double dt, in Motion m)
    {
        if (Anim == null) return;
        var fdt = (float)dt;
        var pose = m.Pose;
        var moving = m.Speed > 0.25f && (pose is PersonPose.Walk or PersonPose.Carry or PersonPose.Push or PersonPose.Reel);
        _phase += fdt;
        var first = _current == "";
        // a load is taken from the floor and put down again with the whole body
        if (pose != _pose && !first && m.Lifts)
        {
            if (pose == PersonPose.Carry) { _lift = LiftTime; _lower = 0; }
            else if (_pose == PersonPose.Carry) { _lower = LiftTime; _lift = 0; }
        }
        _pose = pose;
        if (!m.Lifts || pose == PersonPose.Carry && _lower > 0) _lift = _lower = 0;
        if (_lower > 0 && moving) _lower = 0;
        if (_lift > 0 || _lower > 0)
        {
            var back = _lower > 0;
            if (_current != (back ? "lower" : "lift"))
            {
                Anim.Play("own/Lift", 0.15, back ? -LiftRate : LiftRate, back);
                _current = back ? "lower" : "lift";
                Strict(true);
            }
            Anim.Advance(dt);
            if (back) _lower -= fdt; else _lift -= fdt;
        }
        else
        {
            var name = Clip(m, moving, fdt, out var rate, out var blend);
            if (!Anim.HasAnimation(name)) name = moving ? "Walk" : "Idle_Neutral";
            if (name != _current)
            {
                Anim.Play(name, first ? 0 : blend);
                // not everyone starts a clip at its first frame; a walk goes on in step
                if (!moving) Anim.Seek(_seed * 0.37 % Math.Max(0.1, Anim.CurrentAnimationLength), true);
                _current = name;
                _settle = blend * 2 + 0.3f;
            }
            _settle -= fdt * rate;
            // after one of our clips every bone the next one does not move has to go back to rest; costs time, so
            // not for people who have just been walking or standing for a while
            Strict(_settle > 0 || name.StartsWith("own/", StringComparison.Ordinal));
            Anim.Advance(dt * rate);
        }
        if (Skel == null || _uaL < 0) return;
        _scoot = Mathf.MoveToward(_scoot, pose is PersonPose.Type or PersonPose.Sit ? m.Scoot : 0, fdt * 0.5f);
        Model.Position = new Vector3(0, 0, _scoot);
        if (Mug != null) Mug.Visible = pose == PersonPose.Sip;
        if (m.Detail && (pose is PersonPose.Type or PersonPose.Push or PersonPose.Work or PersonPose.Ride)) Touch();
        Hold(pose, m);
        StandTool(pose == PersonPose.Work);
        // badge in at a secure door: right hand up to the reader beside the door
        if (m.Badge > 0.01f)
        {
            Aim(_uaR, new Vector3(-0.45f, -0.35f, 0.85f), m.Badge);
            Aim(_laR, new Vector3(-0.15f, 0.25f, 1f), m.Badge);
        }
        if (!m.Detail || Mathf.Abs(m.HeadYaw) < 0.01f) return;
        // the head turns to look at someone or around
        Turn(_neck >= 0 ? _neck : _head, m.HeadYaw * 0.45f, 0);
        Turn(_head, m.HeadYaw * 0.55f, 0);
    }

    /// <summary>Only on a change: every time it is set the player throws its track cache away.</summary>
    void Strict(bool on)
    {
        if (_strict == on) return;
        Anim.Deterministic = _strict = on;
    }

    /// <summary>The palm of a hand in the figure's own space (metres).</summary>
    Vector3 Palm(int wrist)
    {
        var g = Skel.GetBoneGlobalPose(wrist);
        return Model.Transform * (g.Origin + g.Basis.Y.Normalized() * 0.1f);
    }

    /// <summary>Keep the crate or the reel between the hands.</summary>
    void Hold(PersonPose pose, in Motion m)
    {
        if (pose == PersonPose.Carry || _lower > 0)
        {
            _crate ??= GetNodeOrNull<Node3D>("Crate");
            if (_crate == null) return;
            if (_lower > 0) _crate.Visible = true;
            // on the floor until the hands have it (the first half second of the clip), then along with them
            var at = (Palm(_haL) + Palm(_haR)) / 2 + new Vector3(0, 0.155f, 0.06f);
            if (at.Y < 0.16f) at.Y = 0.16f;
            var clip = _lift > 0 ? (LiftTime - _lift) * LiftRate : _lower > 0 ? _lower * LiftRate : 9;
            if (clip < 0.55f) at = new Vector3(0, 0.16f, 0.46f);
            else if (clip < 0.75f) at = new Vector3(0, 0.16f, 0.46f).Lerp(at, (clip - 0.55f) / 0.2f);
            _crate.Position = at;
        }
        else if (pose == PersonPose.Reel)
        {
            _reelP ??= GetNodeOrNull<Node3D>("ReelP"); _reelF ??= GetNodeOrNull<Node3D>("ReelF");
            var at = (Palm(_haL) + Palm(_haR)) / 2;
            if (_reelP != null) _reelP.Position = at;
            if (_reelF != null) _reelF.Position = at;
        }
    }

    /// <summary>At work the toolbox or bucket stands on the floor beside the person, otherwise it hangs in the hand.</summary>
    void StandTool(bool down)
    {
        if (Tool == null || ToolStands <= 0 || !Tool.IsInsideTree()) return;
        // two hands needed for something else: the tool is left behind meanwhile
        var away = _pose is PersonPose.Carry or PersonPose.Push or PersonPose.Sit or PersonPose.Type or PersonPose.Ride or PersonPose.Sip || _lower > 0;
        if (away && Tool.Visible) { Tool.Visible = false; _toolAway = true; }
        else if (!away && _toolAway) { Tool.Visible = true; _toolAway = false; }
        if (Tool.TopLevel != down)
        {
            Tool.TopLevel = down;
            if (!down) Tool.Transform = Transform3D.Identity;
        }
        if (down) Tool.GlobalTransform = GlobalTransform * new Transform3D(new Basis(Vector3.Up, 0.4f) * new Basis(Vector3.Right, Mathf.Pi), new Vector3(-0.48f, ToolStands, 0.02f));
    }

    /// <summary>
    /// The clips put the hands on things for someone of the usual size; taller, shorter, slimmer and broader people
    /// bend their elbows a little more or less so their hands are still on the keys, the handle or the rack.
    /// </summary>
    void Touch()
    {
        var k = new Vector3(Size / Model.Scale.X, Size / Model.Scale.Y, Size / Model.Scale.Z);
        if (Mathf.Abs(k.X - 1) + Mathf.Abs(k.Y - 1) + Mathf.Abs(k.Z - 1) < 0.01f) return;
        Reach(_uaL, _laL, _haL, k); Reach(_uaR, _laR, _haR, k);
    }

    void Reach(int upper, int lower, int wrist, Vector3 k)
    {
        if (wrist < 0) return;
        var hand = Skel.GetBoneGlobalPose(wrist);
        var a = Skel.GetBoneGlobalPose(upper); var b = Skel.GetBoneGlobalPose(lower);
        var goal = hand.Origin * k;
        float la = a.Origin.DistanceTo(b.Origin), lb = b.Origin.DistanceTo(hand.Origin);
        var d = goal - a.Origin; var dist = Mathf.Clamp(d.Length(), Mathf.Abs(la - lb) + 0.01f, (la + lb) * 0.998f);
        var n = d.Normalized();
        var side = b.Origin - a.Origin; side -= n * side.Dot(n);
        if (side.LengthSquared() < 1e-6f) return;
        var c = (la * la + dist * dist - lb * lb) / (2 * la * dist);
        var elbow = a.Origin + n * la * c + side.Normalized() * la * Mathf.Sqrt(Mathf.Max(0, 1 - c * c));
        a.Basis = new Basis(Arc(b.Origin - a.Origin, elbow - a.Origin)) * a.Basis;
        Skel.SetBoneGlobalPose(upper, a);
        b = Skel.GetBoneGlobalPose(lower);
        b.Basis = new Basis(Arc(Skel.GetBoneGlobalPose(wrist).Origin - b.Origin, a.Origin + n * dist - b.Origin)) * b.Basis;
        Skel.SetBoneGlobalPose(lower, b);
        hand.Origin = Skel.GetBoneGlobalPose(wrist).Origin;
        Skel.SetBoneGlobalPose(wrist, hand);
    }

    static Quaternion Arc(Vector3 from, Vector3 to)
    {
        from = from.Normalized(); to = to.Normalized();
        var axis = from.Cross(to);
        return axis.LengthSquared() < 1e-9f ? Quaternion.Identity : new Quaternion(axis.Normalized(), from.AngleTo(to));
    }

    /// <summary>Turn a bone about the model's vertical axis (yaw) and its side axis (pitch, + looks down).</summary>
    void Turn(int bone, float yaw, float pitch)
    {
        if (bone < 0 || Mathf.Abs(yaw) + Mathf.Abs(pitch) < 1e-3f) return;
        var g = Skel.GetBoneGlobalPose(bone);
        g.Basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch) * g.Basis;
        Skel.SetBoneGlobalPose(bone, g);
    }

    /// <summary>
    /// Turn a bone so it points (its +Y axis) along <paramref name="dir"/> in model space, all the way or by
    /// <paramref name="weight"/> of the way from where the clip holds it. The right side passes mirrored x values itself.
    /// </summary>
    void Aim(int bone, Vector3 dir, float weight = 1)
    {
        if (bone < 0 || weight <= 0.001f) return;
        var g = Skel.GetBoneGlobalPose(bone);
        var from = g.Basis.Y.Normalized();
        var to = dir.Normalized();
        var axis = from.Cross(to);
        if (axis.LengthSquared() < 1e-6f) return;
        var q = new Quaternion(axis.Normalized(), from.AngleTo(to) * Mathf.Min(1, weight));
        g.Basis = new Basis(q) * g.Basis;
        Skel.SetBoneGlobalPose(bone, g);
    }
}

/// <summary>Extra kit a person wears or carries on top of the outfit (bone-attached small meshes, culled with distance).</summary>
[Flags]
public enum Gear
{
    None = 0,
    /// <summary>Security: peaked cap, shoulder radio and a chest badge.</summary>
    Guard = 1,
    /// <summary>Tool pouches on the belt.</summary>
    Pouches = 2,
    /// <summary>Lanyard with an ID card (company colour), or the cyan visitor pass.</summary>
    Lanyard = 4,
    Visitor = 8,
    Glasses = 16,
    /// <summary>Chef's toque.</summary>
    Toque = 32,
    /// <summary>Cleaner's bucket instead of a toolbox.</summary>
    Bucket = 64,
    /// <summary>Toolbox in the right hand.</summary>
    Toolbox = 128,
    /// <summary>Headset (NOC, helpdesk, SOC).</summary>
    Headset = 256,
    /// <summary>Round Z1: the auditor's clipboard, the guide's little flag in the company colour, a press camera.</summary>
    Clipboard = 512,
    TourFlag = 1024,
    Camera = 2048,
    /// <summary>Round Z2: the grower's crate of tomatoes for the canteen.</summary>
    Crate = 4096,
}

public static class People
{
    /// <summary>One outfit model: file, build, and which of its materials are the shirt, trousers and hair.</summary>
    sealed record Outfit(string File, bool Female, string[] Shirt, string[] Trousers, string[] Hair, bool HatHead = false);

    static readonly Dictionary<string, Outfit> Outfits = new()
    {
        ["Male_Worker"] = new("Male_Worker", false, new[] { "LightBrown" }, new[] { "Brown", "Brown2" }, new[] { "Eyebrows", "Moustache" }, true),
        ["Male_Suit"] = new("Male_Suit", false, new[] { "Suit" }, new[] { "Suit" }, new[] { "Hair", "Eyebrows" }),
        ["Male_Casual_2"] = new("Male_Casual_2", false, new[] { "LightBrown" }, new[] { "LightBlue" }, new[] { "Hair", "Eyebrows" }),
        ["Male_Casual_Hoodie"] = new("Male_Casual_Hoodie", false, new[] { "Purple" }, new[] { "LightBlue" }, new[] { "Hair", "Eyebrows" }),
        ["Male_Farmer"] = new("Male_Farmer", false, new[] { "LightBlue" }, new[] { "Brown" }, new[] { "Eyebrows" }, true),
        ["Male_Swat"] = new("Male_Swat", false, new[] { "Swat" }, new[] { "Swat" }, new string[0], true),
        ["Female_Worker"] = new("Female_Worker", true, new[] { "White" }, new[] { "Brown", "Brown_02" }, new[] { "DarkBrown" }, true),
        ["Female_Suit"] = new("Female_Suit", true, new[] { "Black" }, new[] { "Black" }, new[] { "Hair_Brown", "Hair_Blond" }),
        ["Female_Casual"] = new("Female_Casual", true, new[] { "White" }, new[] { "Orange" }, new[] { "Hair_Brown", "Hair_Blond" }),
        ["Female_Formal"] = new("Female_Formal", true, new[] { "LimeGreen" }, new string[0], new[] { "Red" }),
        ["Female_Soldier"] = new("Female_Soldier", true, new[] { "Swat" }, new[] { "Swat" }, new[] { "Hair_Brown" }),
    };

    /// <summary>Heads without a hat, swapped between outfits of the same build for more faces and hair styles; the *_Head files are heads only.</summary>
    static readonly string[] MaleHeads = { "Male_Suit", "Male_Casual_2", "Male_Casual_Hoodie", "Male_Adventurer_Head", "Male_Beach_Head" };
    static readonly string[] FemaleHeads = { "Female_Casual", "Female_Suit", "Female_Formal", "Female_Adventurer_Head", "Female_Soldier", "Female_SciFi_Head" };
    /// <summary>Hair and eyebrow materials of each head (names differ per file: in the formal head "Red" is the hair).</summary>
    static readonly Dictionary<string, string[]> HeadHair = new()
    {
        ["Female_Formal"] = new[] { "Red" },
        ["Female_Worker"] = new[] { "DarkBrown" },
        ["Female_SciFi_Head"] = new[] { "Hair_Black" },
    };
    static readonly string[] HairNames = { "Hair", "Hair_Brown", "Hair_Blond", "Hair_Black", "Eyebrows", "Moustache" };

    // natural skin tones and hair colours
    static readonly Color[] Skin = {
        new("#f2cfb4"), new("#e3b48f"), new("#c98e66"), new("#a26a45"), new("#74482d"), new("#ecc2a0"), new("#8a5a3a"),
        new("#f6d7c3"), new("#d7a27c"), new("#5c3a26"), new("#b97f58"),
    };
    static readonly Color[] HairColor = { new("#2a1f1a"), new("#5b3b24"), new("#8a5a32"), new("#c79a5c"), new("#e0c48a"), new("#9b3f22"), new("#b9b4ad"), new("#1b1b1f"), new("#3b2a20"), new("#dcd8d0") };
    // everyday clothes: warm, saturated but not neon
    static readonly Color[] Shirts = {
        new("#d9493b"), new("#3f7fc2"), new("#f2c14e"), new("#4f9d5a"), new("#e9e4da"), new("#8a5bb5"), new("#e47a3a"),
        new("#2f9d9a"), new("#f08aa0"), new("#5a6b7d"), new("#b23a5a"), new("#7ab8e0"), new("#f4f1ea"), new("#2b3a55"),
    };
    // smart casual for the office: muted knitwear and shirt colours
    static readonly Color[] OfficeTops = {
        new("#e8e4dc"), new("#9fb6cc"), new("#3e4a5c"), new("#7d8b6a"), new("#b98a6a"), new("#5c6f8a"), new("#d9c9b0"), new("#8a3f4a"), new("#f2efe8"), new("#4a6b6b"),
    };
    static readonly Color[] Jeans = { new("#3d5a80"), new("#6f8fb5"), new("#2b2f36"), new("#a8916a"), new("#4b6a8f"), new("#56606b"), new("#7a5c45"), new("#d8cfbd") };
    static readonly Color[] Chinos = { new("#c8b48f"), new("#3b4250"), new("#5d6a55"), new("#2b2f36"), new("#8f7d63"), new("#46505f") };
    static readonly Color[] Suits = { new("#2b3442"), new("#3c4656"), new("#5b6370"), new("#1f2630"), new("#6b5a4a"), new("#2f4a6b") };
    static readonly Color[] BoardSuits = { new("#1d222b"), new("#262c36"), new("#2a2f3a"), new("#1f2a3d"), new("#33302d") };
    static readonly Color[] Ties = { new("#8a2433"), new("#24406b"), new("#5b2a5e"), new("#2f5a3e"), new("#a0782a"), new("#3a3f47") };

    static readonly Color Navy = new("#1d2b46"), NavyDark = new("#12161e"), HiVisYellow = new("#d8f03a"), HiVisOrange = new("#ff6a12");

    static readonly Dictionary<string, PackedScene> Scenes = new();

    static PackedScene Scene(string file)
    {
        if (Scenes.TryGetValue(file, out var s)) return s;
        s = GD.Load<PackedScene>($"res://assets/models/people/{file}.glb");
        Scenes[file] = s;
        return s;
    }

    static readonly Dictionary<string, (Mesh mesh, Skin skin)> Heads = new();

    static (Mesh, Skin) Head(string file)
    {
        if (Heads.TryGetValue(file, out var h)) return h;
        var donor = Scene(file).Instantiate<Node3D>();
        foreach (var c in donor.FindChildren("*_Head", "MeshInstance3D", true, false))
            if (c is MeshInstance3D mi) { h = (mi.Mesh, mi.Skin); break; }
        donor.Free();
        Heads[file] = h;
        return h;
    }

    static readonly Dictionary<(string, string), Aabb> Boxes = new();

    /// <summary>Rest-pose bounds of the surfaces with this material in an outfit (model space), to place bands and belts.</summary>
    static Aabb SurfaceBox(Node3D model, string file, string material)
    {
        if (Boxes.TryGetValue((file, material), out var box)) return box;
        var first = true;
        foreach (var n in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (n is not MeshInstance3D mi || mi.Mesh is not ArrayMesh am) continue;
            for (var i = 0; i < am.GetSurfaceCount(); i++)
            {
                if (am.SurfaceGetMaterial(i)?.ResourceName != material) continue;
                var verts = am.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                foreach (var v in verts)
                {
                    if (first) { box = new Aabb(v, Vector3.Zero); first = false; }
                    else box = box.Expand(v);
                }
            }
        }
        Boxes[(file, material)] = box;
        return box;
    }

    /// <summary>Step 11: your own staff wear the company colour (shirts under the vests, ties, lanyards); null = their usual clothes.</summary>
    public static Color? CompanyColor;

    /// <summary>How a person is dressed: the outfit, each material's look, the head and the extra gear.</summary>
    sealed class Look
    {
        public string File = "Male_Casual_2";
        public bool Female;
        /// <summary>Swap the head for one from the pool (no hat): office people, guards, indoor technicians.</summary>
        public bool SwapHead;
        public Gear Gear;
        public Color Lanyard = Brand.Cooling;
        public Color Vest, Helmet, Shirt, Trousers, Shoes = new("#2b2724");
        public Color? Tie;
        public Trim ShirtTrim, TrousersTrim;
        public Color TrimColor = new("#c9cdd2");
        public bool HiVis;
    }

    /// <summary>Pick the outfit and colours for a role. Deterministic per id, so a person keeps their look.</summary>
    static Look Dress(Role role, int id, StaffRole staff)
    {
        var v = Math.Abs(id);
        var l = new Look { Female = (v * 7 + 3) % 5 < 2 };  // about 40 % women
        var female = l.Female;
        l.Shirt = Shirts[v * 5 % Shirts.Length];
        l.Trousers = Jeans[v * 3 % Jeans.Length];
        // site and technical crews: workwear, a vest in their trade colour, belt with pouches; a helmet outdoors only
        void Worker(Color vest, Color helmet, Color shirt, bool hat, bool hiVis = true, Color? trousers = null)
        {
            l.File = female ? "Female_Worker" : "Male_Worker";
            l.Vest = vest; l.Helmet = helmet; l.Shirt = shirt; l.HiVis = hiVis;
            l.Trousers = trousers ?? new Color("#3a3d42");
            l.TrousersTrim = Trim.Belt;
            l.SwapHead = !hat;
            l.Gear |= Gear.Pouches;
        }
        // suits: directors in dark cloth and a tie, managers and sales a little lighter, some with an open collar
        void Suit(Color suit, Color? tie)
        {
            l.File = female ? (v % 3 == 0 ? "Female_Formal" : "Female_Suit") : "Male_Suit";
            l.Shirt = l.File == "Female_Formal" ? OfficeTops[v * 5 % OfficeTops.Length] : suit;
            l.Trousers = suit;
            l.Tie = tie;
            l.SwapHead = true;
        }
        // smart casual: knitwear or shirts with chinos or dark jeans
        void Casual(Color? shirt = null, Color? trousers = null)
        {
            l.File = female ? (v % 2 == 0 ? "Female_Casual" : "Female_Formal") : (v % 2 == 0 ? "Male_Casual_2" : "Male_Casual_Hoodie");
            l.Shirt = shirt ?? Shirts[v * 5 % Shirts.Length];
            l.Trousers = trousers ?? Jeans[v * 3 % Jeans.Length];
            l.SwapHead = true;
        }
        void Office()
        {
            Casual(OfficeTops[v * 7 % OfficeTops.Length], v % 3 == 0 ? Jeans[2] : Chinos[v % Chinos.Length]);
            l.Gear |= Gear.Lanyard;
            l.Lanyard = CompanyColor ?? Brand.Cooling;
        }
        var company = CompanyColor ?? new Color("#dfe3e8");
        switch (role)
        {
            case Role.Builder: Worker(HiVisOrange, new Color("#ffd23e"), new Color("#c9b48a"), true, true, new Color("#4b4a3f")); l.Gear |= Gear.Toolbox; break;
            case Role.Fitter: Worker(new Color("#2f5d9a"), new Color("#24466f"), new Color("#d9dde2"), true, true, new Color("#2a3a52")); l.TrimColor = HiVisYellow; break;
            case Role.Engineer: Worker(Brand.Power, new Color("#f4f4f0"), new Color("#e9e4da"), true); l.Gear |= Gear.Toolbox; break;
            case Role.Visitor:
                if (v % 4 == 0) Suit(Suits[v % Suits.Length], v % 8 == 0 ? Ties[v % Ties.Length] : null); else Casual();
                l.Gear |= Gear.Lanyard | Gear.Visitor;
                break;
            case Role.Guest:
                switch (Simulation.GuestKindOf(id))
                {
                    case GuestKind.Inspector:
                        Suit(new Color("#5d636b"), v % 2 == 0 ? new Color("#7a2630") : null);
                        l.Gear |= Gear.Lanyard | Gear.Visitor | Gear.Clipboard | Gear.Glasses;
                        break;
                    case GuestKind.Compliance:
                        Office(); l.Gear |= Gear.Glasses;
                        break;
                    case GuestKind.Guide:
                        Casual(company, Chinos[v % Chinos.Length]);
                        l.Gear |= Gear.Lanyard | Gear.TourFlag; l.Lanyard = CompanyColor ?? Brand.Cooling;
                        break;
                    case GuestKind.Pupil or GuestKind.Teacher:
                        // a school class in yellow safety vests over their own clothes
                        Worker(HiVisYellow, default, Shirts[v * 5 % Shirts.Length], false, true, Jeans[v * 3 % Jeans.Length]);
                        l.Gear &= ~Gear.Pouches; l.TrousersTrim = Trim.None;
                        if (Simulation.GuestKindOf(id) == GuestKind.Teacher) l.Gear |= Gear.Lanyard | Gear.Visitor | Gear.Glasses;
                        break;
                    case GuestKind.Vip:
                        Suit(BoardSuits[v % BoardSuits.Length], Ties[v % Ties.Length]);
                        l.Gear |= Gear.Lanyard | Gear.Visitor;
                        break;
                    case GuestKind.Grower:
                        // the grower next door: work shirt, jeans, a green body warmer look, and the crate
                        Casual(new Color("#5d7d4a"), Jeans[v % Jeans.Length]);
                        l.Gear |= Gear.Visitor | Gear.Crate;
                        break;
                    case GuestKind.Press:
                        Casual();
                        l.Gear |= Gear.Lanyard | Gear.Visitor | (v % 2 == 0 ? Gear.Camera : Gear.Clipboard);
                        break;
                    default:
                        Suit(Suits[v % Suits.Length], null);
                        l.Gear |= Gear.Lanyard | Gear.Visitor;
                        break;
                }
                break;
            case Role.Staff when id < 0: Worker(HiVisOrange, new Color("#ff8a2a"), new Color("#c9b48a"), true); break;
            case Role.Staff when id >= Simulation.TeamEmpBase: Office(); break;
            case Role.Staff when id >= Simulation.RepEmpBase:
                Suit(Suits[v % Suits.Length], v % 3 == 0 ? null : Ties[v % Ties.Length]);
                l.Gear |= Gear.Lanyard; l.Lanyard = CompanyColor ?? Brand.Cooling;
                break;
            case Role.Staff when id >= Simulation.ExecEmpBase:
                {
                    var exec = (Exec)(id - Simulation.ExecEmpBase);
                    if (Org.IsBoard(exec)) Suit(BoardSuits[v % BoardSuits.Length], exec == Exec.Ceo && CompanyColor is { } cc ? cc : Ties[v % Ties.Length]);
                    else
                    {
                        Suit(Suits[v % Suits.Length], v % 2 == 0 ? Ties[v % Ties.Length] : null);
                        l.Gear |= Gear.Lanyard; l.Lanyard = CompanyColor ?? Brand.Cooling;
                    }
                    if (v % 3 != 1) l.Gear |= Gear.Glasses;
                }
                break;
            case Role.Staff:
                switch (staff)
                {
                    case StaffRole.Electrical or StaffRole.RemoteHands: Worker(Brand.Power, default, company, false); l.Gear |= Gear.Toolbox; break;
                    case StaffRole.GeneratorTech: Worker(Brand.Power, new Color("#f4f4f0"), company, true); l.Gear |= Gear.Toolbox; break;
                    case StaffRole.Cooling: Worker(Brand.Cooling, default, company, false); l.Gear |= Gear.Toolbox; break;
                    case StaffRole.NetworkEng: Worker(Brand.Fiber, default, company, false); break;
                    case StaffRole.FireSafety: Worker(new Color("#d23c32"), new Color("#d23c32"), new Color("#2b2f36"), true, true, new Color("#2b2f36")); break;
                    case StaffRole.Logistics: Worker(HiVisOrange, default, new Color("#3b4f66"), false, true, new Color("#2f3742")); break;
                    case StaffRole.Guard:
                        l.File = female ? "Female_Soldier" : "Male_Swat";
                        l.Shirt = Navy; l.Trousers = Navy; l.TrimColor = new Color("#e8e4d4");
                        l.SwapHead = true; l.Gear |= Gear.Guard;
                        break;
                    case StaffRole.Gardener: l.File = "Male_Farmer"; l.Shirt = new Color("#4f7d3a"); l.Trousers = new Color("#3e4a33"); break;
                    case StaffRole.Cleaner:
                        if (female) v -= v % 2;
                        Casual(CompanyColor ?? new Color("#4fa3a5"), new Color("#3a3f47"));
                        l.ShirtTrim = Trim.Apron; l.TrimColor = new Color("#2d5d6a");
                        l.Gear |= Gear.Bucket;
                        break;
                    case StaffRole.Canteen:
                        if (female) v -= v % 2;
                        Casual(new Color("#f4f1ea"), new Color("#f0ede6"));
                        l.ShirtTrim = Trim.Apron; l.TrousersTrim = Trim.Check; l.TrimColor = new Color("#2b2f36");
                        l.Gear |= Gear.Toque;
                        break;
                    case StaffRole.Receptionist:
                        Suit(Suits[v % Suits.Length], CompanyColor);
                        l.Gear |= Gear.Lanyard | Gear.Headset; l.Lanyard = CompanyColor ?? Brand.Cooling;
                        break;
                    case StaffRole.Noc or StaffRole.Helpdesk or StaffRole.SocAnalyst: Office(); l.Gear |= Gear.Headset; break;
                    default: Office(); if (v % 4 == 0) l.Gear |= Gear.Glasses; break;
                }
                break;
        }
        return l;
    }

    /// <summary>Build a person; node names Crate, Cart, Rack, Tool, ReelP and ReelF are props the world view shows.</summary>
    public static PersonFigure Create(Role role, int id, StaffRole staff)
    {
        var look = Dress(role, id, staff);
        var outfit = Outfits[look.File];
        var root = new PersonFigure { Name = "Person" };
        var model = Scene(look.File).Instantiate<Node3D>();
        model.Name = "Model";
        var v = Math.Abs(id);
        // body types: taller and shorter, slim and broad (the whole figure, so props and seats still fit)
        var wide = 0.93f + 0.17f * ((v * 37 + 11) % 100) / 100f;
        var tall = (0.95f + 0.1f * ((v * 53 + 29) % 100) / 100f) * (look.Female ? 0.98f : 1f);
        model.Scale = new Vector3(wide, tall, 0.96f + 0.08f * (wide - 0.93f) / 0.17f) * 0.94f;
        // round Z1: school children on a tour
        if (role == Role.Guest && Simulation.GuestKindOf(id) == GuestKind.Pupil) model.Scale *= 0.7f + 0.06f * ((v * 13) % 10) / 10f;
        root.AddChild(model);
        var headFile = look.File;
        if (look.SwapHead || outfit.HatHead && look.SwapHead)
        {
            var pool = outfit.Female ? FemaleHeads : MaleHeads;
            var donor = pool[(v / 2 + v * 3) % pool.Length];
            if (donor != look.File)
                foreach (var n in model.FindChildren("*_Head", "MeshInstance3D", true, false))
                    if (n is MeshInstance3D mi) { var (mesh, skin) = Head(donor); if (mesh != null) { mi.Mesh = mesh; mi.Skin = skin; headFile = donor; } }
        }
        Clothe(model, look, outfit, headFile, v);
        root.Bind(model, v, look.Female);
        Props(root, role, id, staff, look);
        return root;
    }

    /// <summary>Give every surface its look: skin (with blush, stubble or beard), hair, clothes with their trims, shoes.</summary>
    static void Clothe(Node3D model, Look l, Outfit outfit, string headFile, int v)
    {
        var skin = Skin[v % Skin.Length];
        var hair = HairColor[(v * 7 + 3) % HairColor.Length];
        var beard = l.Female ? 0 : (v * 11 + 5) % 7 switch { 0 => 1f, 1 or 2 => 0.4f, _ => 0f };
        if (l.Gear.HasFlag(Gear.Guard)) beard = Mathf.Min(beard, 0.4f);
        var skinMat = PeopleLook.Skin(skin, beard, hair.Darkened(0.25f));
        var hairMat = PeopleLook.Cloth(hair, Trim.Hair);
        var browMat = PeopleLook.Cloth(hair.Darkened(0.2f), rough: 0.7f);
        var hairNames = HeadHair.TryGetValue(headFile, out var hh) ? hh : HairNames;
        Material shirt = PeopleLook.Cloth(l.Shirt, l.ShirtTrim, ShirtBand(model, l), l.TrimColor);
        Material trousers = PeopleLook.Cloth(l.Trousers, l.TrousersTrim, TrouserBand(model, l, outfit), l.TrimColor, 0.9f);
        foreach (var n in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (n is not MeshInstance3D mi) continue;
            var isHead = mi.Name.ToString().EndsWith("_Head");
            var isLegs = mi.Name.ToString().EndsWith("_Legs") || mi.Name.ToString().EndsWith("_Pants");
            var isFeet = mi.Name.ToString().EndsWith("_Feet");
            for (var i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                var name = mi.Mesh.SurfaceGetMaterial(i)?.ResourceName ?? "";
                Material m = null;
                if (name is "Skin" or "Skin_Darker") m = name == "Skin" ? skinMat : PeopleLook.Skin(skin.Darkened(0.1f), beard, hair.Darkened(0.25f));
                else if (isHead && Array.IndexOf(hairNames, name) >= 0) m = name is "Eyebrows" or "Hair_Brown" && hairNames == HairNames && headFile is not ("Female_Adventurer_Head" or "Female_Soldier") ? browMat : hairMat;
                else if (isHead && name == "Earrings") m = PeopleLook.Cloth(new Color("#d8c27a"), rough: 0.3f);
                else if (isHead && name == "Blue") m = PeopleLook.Cloth(new Color("#2b2f36"), rough: 0.4f);
                else if (isHead && name == "Worker_Yellow") m = PeopleLook.Cloth(l.Helmet, rough: 0.35f);
                else if (isHead) continue;
                else if (name == "Worker_Vest") m = PeopleLook.Cloth(l.Vest, l.HiVis ? Trim.HiVis : Trim.None, VestBand(model, l), l.TrimColor, 0.7f);
                else if (name == "Worker_Yellow") m = PeopleLook.Cloth(l.Vest.Lightened(0.1f), rough: 0.7f);
                else if (name == "Tie") m = PeopleLook.Cloth(l.Tie ?? new Color("#f2f0ec"), rough: 0.6f);
                else if (name is "Swat_Black" or "Black" && l.File is "Male_Swat" or "Female_Soldier")
                    m = isLegs || isFeet ? PeopleLook.Cloth(NavyDark, rough: 0.7f) : PeopleLook.Cloth(NavyDark, Trim.Security, new Vector4(l.Female ? 1.37f : 1.38f, 0, 0, 0), l.TrimColor, 0.7f);
                else if (isFeet && name != "White") m = PeopleLook.Cloth(l.Shoes, rough: 0.45f);
                else if (Array.IndexOf(outfit.Shirt, name) >= 0 && !(isLegs && outfit.Shirt == outfit.Trousers)) m = shirt;
                else if (Array.IndexOf(outfit.Trousers, name) >= 0) m = trousers;
                else if (l.File == "Female_Formal" && isLegs && name == "LimeGreen") m = shirt;
                else if (name is "White") m = PeopleLook.Cloth(new Color("#f1efe9"), l.ShirtTrim == Trim.Apron ? Trim.Apron : Trim.None, ShirtBand(model, l), l.TrimColor);
                else if (name is "Grey" or "Brown2" or "Brown_02") m = PeopleLook.Cloth(l.Trousers.Darkened(0.15f), isLegs ? l.TrousersTrim : Trim.None, TrouserBand(model, l, outfit), l.TrimColor);
                if (m != null) mi.SetSurfaceOverrideMaterial(i, m);
            }
        }
    }

    /// <summary>Band parameters for the shirt trim: the security print sits mid-back, an apron from the knees to the chest.</summary>
    static Vector4 ShirtBand(Node3D model, Look l) => l.ShirtTrim switch
    {
        Trim.Apron => new Vector4(0.45f, l.Female ? 1.4f : 1.38f, 0, 0),
        _ => default,
    };

    static Vector4 TrouserBand(Node3D model, Look l, Outfit o)
    {
        if (l.TrousersTrim != Trim.Belt || o.Trousers.Length == 0) return l.ShirtTrim == Trim.Apron ? new Vector4(0.45f, l.Female ? 1.4f : 1.38f, 0, 0) : default;
        var top = SurfaceBox(model, l.File, o.Trousers[0]).End.Y;
        return new Vector4(top - 0.055f, top - 0.012f, 0, 0);
    }

    static Vector4 VestBand(Node3D model, Look l)
    {
        var b = SurfaceBox(model, l.File, "Worker_Vest");
        return new Vector4(b.Position.Y + b.Size.Y * 0.2f, b.Position.Y + b.Size.Y * 0.5f, 0.075f, 0);
    }

    // shared meshes and materials of the gear, so a crowd adds no new resources
    static readonly Dictionary<string, Mesh> GearMeshes = new();
    static Mesh BoxM(Vector3 s) => GearMeshes.TryGetValue("b" + s, out var m) ? m : GearMeshes["b" + s] = new BoxMesh { Size = s };
    static Mesh CylM(float r, float h, float top = -1, int seg = 14) => GearMeshes.TryGetValue($"c{r}/{h}/{top}/{seg}", out var m) ? m
        : GearMeshes[$"c{r}/{h}/{top}/{seg}"] = new CylinderMesh { BottomRadius = r, TopRadius = top < 0 ? r : top, Height = h, RadialSegments = seg, Rings = 1 };
    static Mesh RingM(float r, float t) => GearMeshes.TryGetValue($"t{r}/{t}", out var m) ? m
        : GearMeshes[$"t{r}/{t}"] = new TorusMesh { InnerRadius = r - t, OuterRadius = r, Rings = 16, RingSegments = 6 };
    static Mesh BallM(float r) => GearMeshes.TryGetValue($"s{r}", out var m) ? m : GearMeshes[$"s{r}"] = new SphereMesh { Radius = r, Height = 2 * r, RadialSegments = 14, Rings = 7 };

    /// <summary>A small part of the gear in model space (rest pose), hidden beyond <paramref name="range"/> metres and without shadow.</summary>
    static MeshInstance3D Part(Node3D holder, Mesh mesh, Vector3 pos, Material mat, Vector3 rotDeg = default, Vector3? scale = null, float range = 32)
    {
        var mi = new MeshInstance3D
        {
            Mesh = mesh, Position = pos, RotationDegrees = rotDeg, Scale = scale ?? Vector3.One, MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = range, VisibilityRangeEndMargin = 2,
            VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled,
        };
        holder.AddChild(mi);
        return mi;
    }

    /// <summary>
    /// A node that follows a bone and whose own space is the model space of the rest pose, so gear can be placed with
    /// model coordinates (y up from the floor, +z the front, +x the person's left) and still moves with the bone.
    /// </summary>
    static Node3D Holder(PersonFigure f, string bone)
    {
        var sk = f.Skel;
        var b = sk?.FindBone(bone) ?? -1;
        if (b < 0) return null;
        // the bind pose of the skin maps the mesh (model space, T-pose) into the bone; the clips' rest pose can differ
        var mesh = f.Model.FindChildren("*_Body", "MeshInstance3D", true, false).OfType<MeshInstance3D>().FirstOrDefault();
        var bind = Transform3D.Identity;
        var found = false;
        if (mesh?.Skin is Skin skin)
            for (var i = 0; i < skin.GetBindCount(); i++)
                if (skin.GetBindName(i) == bone || skin.GetBindBone(i) == b) { bind = skin.GetBindPose(i); found = true; break; }
        if (!found)
        {
            var toModel = sk.Transform;
            for (Node n = sk.GetParent(); n != null && n != f.Model; n = n.GetParent()) if (n is Node3D p) toModel = p.Transform * toModel;
            bind = (toModel * sk.GetBoneGlobalRest(b)).AffineInverse();
        }
        var at = new BoneAttachment3D { BoneName = bone };
        sk.AddChild(at);
        var holder = new Node3D { Name = "Gear" + bone, Transform = bind };
        at.AddChild(holder);
        return holder;
    }

    static void Dress(PersonFigure f, Look l)
    {
        if (f.Skel == null) return;
        Material Mat(Color c, float rough = 0.6f, float metal = 0, bool glow = false) => Models.Mat(c, rough, metal, glow);
        // one bone attachment per bone, shared by all gear on it
        var holders = new Dictionary<string, Node3D>();
        Node3D Holder(string bone) => holders.TryGetValue(bone, out var h) ? h : holders[bone] = People.Holder(f, bone);
        if (l.Gear.HasFlag(Gear.Lanyard))
        {
            var chest = Holder("Chest");
            if (chest != null)
            {
                var strap = Mat(l.Gear.HasFlag(Gear.Visitor) ? Brand.Cooling : l.Lanyard, 0.7f);
                var top = l.Female ? 1.47f : 1.48f; var cardY = l.Female ? 1.27f : 1.25f; var z = l.Female ? 0.2f : 0.195f;
                foreach (var s in new[] { -1, 1 })
                {
                    var a = new Vector3(0.06f * s, top, 0.155f); var b = new Vector3(0.012f * s, cardY + 0.05f, z);
                    var mid = (a + b) / 2; var d = b - a;
                    var strip = Part(chest, BoxM(new Vector3(0.016f, d.Length(), 0.004f)), mid, strap, range: 26);
                    // point the strip from the neck to the card
                    var up = (a - b).Normalized();
                    var fwd = up.Cross(Vector3.Right).Normalized();
                    strip.Basis = new Basis(up.Cross(fwd).Normalized(), up, fwd);
                }
                var card = Part(chest, BoxM(new Vector3(0.055f, 0.08f, 0.004f)), new Vector3(0, cardY, z + 0.004f), Mat(new Color("#f4f6f8"), 0.4f), new Vector3(-8, 0, 0), range: 26);
                Part(chest, BoxM(new Vector3(0.055f, 0.022f, 0.005f)), new Vector3(0, cardY + 0.028f, z + 0.005f), Mat(l.Gear.HasFlag(Gear.Visitor) ? Brand.Cooling : l.Lanyard, 0.5f, glow: l.Gear.HasFlag(Gear.Visitor)), new Vector3(-8, 0, 0), range: 26);
                card.Name = l.Gear.HasFlag(Gear.Visitor) ? "Badge" : "IdCard";
            }
        }
        if (l.Gear.HasFlag(Gear.Guard))
        {
            var head = Holder("Head");
            if (head != null)
            {
                var cap = Mat(NavyDark.Lightened(0.05f), 0.6f);
                Part(head, CylM(0.118f, 0.07f, 0.122f, 18), new Vector3(0, 1.815f, 0.035f), cap, range: 40);
                Part(head, CylM(0.133f, 0.025f, 0.128f, 18), new Vector3(0, 1.86f, 0.045f), cap, new Vector3(-4, 0, 0), range: 40);
                Part(head, CylM(0.121f, 0.016f, 0.121f, 18), new Vector3(0, 1.795f, 0.035f), Mat(new Color("#c9a64a"), 0.35f, 0.7f), range: 28);
                Part(head, BoxM(new Vector3(0.17f, 0.01f, 0.075f)), new Vector3(0, 1.787f, 0.175f), Mat(new Color("#0b0d10"), 0.25f), new Vector3(14, 0, 0), range: 40);
                Part(head, BoxM(new Vector3(0.03f, 0.03f, 0.006f)), new Vector3(0, 1.83f, 0.158f), Mat(new Color("#d8b860"), 0.3f, 0.8f), new Vector3(-10, 0, 0), range: 28);
            }
            var chest = Holder("Chest");
            if (chest != null)
            {
                // shoulder radio with its aerial, and a metal badge on the left chest
                Part(chest, BoxM(new Vector3(0.04f, 0.075f, 0.028f)), new Vector3(-0.1f, 1.43f, 0.165f), Mat(new Color("#15171a"), 0.5f), range: 28);
                Part(chest, CylM(0.004f, 0.06f, -1, 6), new Vector3(-0.112f, 1.495f, 0.165f), Mat(new Color("#15171a"), 0.5f), range: 28);
                Part(chest, BoxM(new Vector3(0.006f, 0.006f, 0.004f)), new Vector3(-0.09f, 1.455f, 0.18f), Mat(Brand.Ok, 0.3f, glow: true), range: 28);
                Part(chest, CylM(0.022f, 0.006f, -1, 6), new Vector3(0.085f, 1.37f, 0.178f), Mat(new Color("#d8b860"), 0.3f, 0.8f), new Vector3(90, 0, 0), range: 28);
            }
        }
        if (l.Gear.HasFlag(Gear.Pouches))
        {
            var hips = Holder("Hips");
            if (hips != null)
            {
                var top = l.Female ? 1.06f : 0.99f;
                var leather = Mat(new Color("#3b2a1e"), 0.55f);
                Part(hips, BoxM(new Vector3(0.05f, 0.11f, 0.09f)), new Vector3(0.175f, top - 0.06f, 0.04f), leather, new Vector3(0, 0, -6), range: 28);
                Part(hips, BoxM(new Vector3(0.045f, 0.085f, 0.07f)), new Vector3(-0.17f, top - 0.05f, 0.05f), leather, new Vector3(0, 0, 6), range: 28);
                // a tape measure and the handle of a hammer
                Part(hips, CylM(0.03f, 0.025f, -1, 10), new Vector3(-0.19f, top - 0.04f, -0.02f), Mat(new Color("#f2c14e"), 0.5f), new Vector3(0, 0, 90), range: 28);
                Part(hips, CylM(0.011f, 0.2f, -1, 6), new Vector3(0.2f, top - 0.13f, 0.0f), Mat(new Color("#9a7550"), 0.6f), new Vector3(0, 0, -4), range: 28);
            }
        }
        if (l.Gear.HasFlag(Gear.Glasses))
        {
            var head = Holder("Head");
            if (head != null)
            {
                var frame = Mat(new Color("#1a1a1c"), 0.35f, 0.3f);
                foreach (var s in new[] { -1f, 1f })
                {
                    Part(head, RingM(0.023f, 0.0055f), new Vector3(0.036f * s, 1.697f, 0.182f), frame, new Vector3(90, 0, 0), new Vector3(1, 1, 0.8f), range: 28);
                    Part(head, BoxM(new Vector3(0.006f, 0.006f, 0.13f)), new Vector3(0.105f * s, 1.702f, 0.115f), frame, new Vector3(0, 6 * s, 0), range: 28);
                }
                Part(head, BoxM(new Vector3(0.026f, 0.006f, 0.006f)), new Vector3(0, 1.702f, 0.184f), frame, range: 28);
            }
        }
        if (l.Gear.HasFlag(Gear.Headset))
        {
            var head = Holder("Head");
            if (head != null)
            {
                var dark = Mat(new Color("#202327"), 0.4f);
                Part(head, RingM(0.125f, 0.008f), new Vector3(0, 1.73f, 0.02f), dark, new Vector3(0, 0, 90), new Vector3(1, 1.05f, 1), range: 28);
                Part(head, CylM(0.03f, 0.02f, -1, 12), new Vector3(0.118f, 1.67f, 0.03f), dark, new Vector3(0, 0, 90), range: 28);
                Part(head, BoxM(new Vector3(0.006f, 0.006f, 0.1f)), new Vector3(0.1f, 1.635f, 0.09f), dark, new Vector3(0, 25, 0), range: 28);
            }
        }
        if (l.Gear.HasFlag(Gear.Toque))
        {
            var head = Holder("Head");
            if (head != null)
            {
                var white = Mat(new Color("#f6f5f0"), 0.9f);
                Part(head, CylM(0.118f, 0.11f, 0.124f, 16), new Vector3(0, 1.83f, 0.03f), white, range: 40);
                Part(head, BallM(0.135f), new Vector3(0, 1.9f, 0.03f), white, scale: new Vector3(1, 0.55f, 1), range: 40);
            }
        }
    }

    static void Props(PersonFigure n, Role role, int id, StaffRole staff, Look look)
    {
        var v = Math.Abs(id);
        var crate = Box(n, new Vector3(0, 1.0f, 0.36f), new Vector3(0.42f, 0.3f, 0.32f), new Color("#c79a5b")); crate.Name = "Crate"; crate.Visible = false;
        // movers push a small trolley with a stack of servers (customer migrations)
        var cart = new Node3D { Name = "Cart", Position = new Vector3(0, 0, 0.8f), Visible = false }; n.AddChild(cart);
        Box(cart, new Vector3(0, 0.18f, 0), new Vector3(0.6f, 0.05f, 0.75f), new Color("#8f989f"), 0.5f, 0.5f);
        Box(cart, new Vector3(0, 0.95f, -0.38f), new Vector3(0.56f, 0.04f, 0.04f), new Color("#2b3036"));
        foreach (var x in new[] { -0.26f, 0.26f }) Box(cart, new Vector3(x, 0.56f, -0.38f), new Vector3(0.04f, 0.8f, 0.04f), new Color("#2b3036"));
        for (var i = 0; i < 4; i++)
        {
            Box(cart, new Vector3(0, 0.25f + i * 0.1f, 0.02f), new Vector3(0.5f, 0.085f, 0.62f), Brand.Rack, 0.5f, 0.3f);
            Box(cart, new Vector3(0.18f, 0.25f + i * 0.1f, 0.335f), new Vector3(0.05f, 0.02f, 0.01f), i % 2 == 0 ? Brand.Ok : Brand.Cooling, glow: true);
        }
        foreach (var (x, z) in new[] { (-0.25f, -0.3f), (0.25f, -0.3f), (-0.25f, 0.3f), (0.25f, 0.3f) }) Ball(cart, new Vector3(x, 0.07f, z), 0.06f, new Color("#2b3036"));
        var rack = Box(n, new Vector3(0, 1.05f, 0.96f), new Vector3(0.6f, 2.0f, 1.0f), Brand.Rack, 0.5f, 0.4f); rack.Name = "Rack"; rack.Visible = false;
        if (role == Role.Engineer || role == Role.Staff && staff is StaffRole.Electrical or StaffRole.GeneratorTech or StaffRole.NetworkEng)
        {
            if (role == Role.Engineer || staff != StaffRole.NetworkEng) Models.CableReel(n, "ReelP", Brand.Power, 0.3f);
            if (role == Role.Engineer || staff == StaffRole.NetworkEng) Models.CableReel(n, "ReelF", Brand.Fiber, 0.22f);
        }
        Dress(n, look);
        // a mug for the coffee break, in the curled right hand (T-pose coordinates: the fingers point to -x, up is +z)
        if (Holder(n, "Wrist.R") is { } grip)
        {
            n.Mug = new Node3D { Name = "Mug", Visible = false }; grip.AddChild(n.Mug);
            var at = new Vector3(-0.685f, n.PalmY - 0.05f, 0.1f);
            Part(n.Mug, CylM(0.034f, 0.095f, 0.038f, 14), at, Models.Mat(v % 3 == 0 ? CompanyColor ?? Brand.Cooling : new Color("#f4f1ea"), 0.35f), new Vector3(90, 0, 0), range: 30);
            Part(n.Mug, CylM(0.033f, 0.004f, -1, 14), at + new Vector3(0, 0, 0.047f), Models.Mat(new Color("#3a2416"), 0.2f), new Vector3(90, 0, 0), range: 20);
        }
        // in the right hand, fixed to the wrist so it swings with the arm: a toolbox, or a cleaner's bucket
        var tool = new Node3D { Name = "Tool" };
        n.Tool = tool;
        // both hands free at work: the toolbox or bucket stands on the floor (height of its handle above the ground)
        n.ToolStands = look.Gear.HasFlag(Gear.Bucket) ? 0.34f : (look.Gear & (Gear.Clipboard | Gear.TourFlag | Gear.Crate | Gear.Camera)) != 0 ? 0 : 0.25f;
        if (n.Skel != null)
        {
            var hand = new BoneAttachment3D { BoneName = "Wrist.R" };
            n.Skel.AddChild(hand);
            hand.AddChild(tool);
        }
        else n.AddChild(tool);
        if (look.Gear.HasFlag(Gear.Bucket))
        {
            var bucket = Models.Mat(new Color("#f2c14e"), 0.45f);
            Part(tool, CylM(0.12f, 0.2f, 0.135f, 14), new Vector3(0, 0.24f, 0), bucket, new Vector3(180, 0, 0), range: 40);
            Part(tool, CylM(0.115f, 0.02f, -1, 14), new Vector3(0, 0.15f, 0), Models.Mat(new Color("#6fb6d9"), 0.1f), range: 28);
            Part(tool, RingM(0.12f, 0.006f), new Vector3(0, 0.12f, 0), Models.Mat(new Color("#8f989f"), 0.4f, 0.6f), new Vector3(0, 0, 90), new Vector3(1, 0.7f, 1), range: 28);
        }
        else if (look.Gear.HasFlag(Gear.Clipboard))
        {
            // a clipboard held along the forearm: hardboard, a sheet of checklist, the metal clip
            Part(tool, BoxM(new Vector3(0.012f, 0.31f, 0.23f)), new Vector3(0.03f, 0.12f, 0.05f), Models.Mat(new Color("#8a6640"), 0.6f), range: 30);
            Part(tool, BoxM(new Vector3(0.004f, 0.27f, 0.2f)), new Vector3(0.038f, 0.11f, 0.05f), Models.Mat(new Color("#f3f1ea"), 0.8f), range: 24);
            Part(tool, BoxM(new Vector3(0.016f, 0.03f, 0.08f)), new Vector3(0.04f, -0.02f, 0.05f), Models.Mat(new Color("#b8bcc2"), 0.3f, 0.8f), range: 24);
            for (var i = 0; i < 4; i++)
                Part(tool, BoxM(new Vector3(0.002f, 0.006f, 0.14f)), new Vector3(0.041f, 0.04f + i * 0.045f, 0.06f), Models.Mat(new Color("#7d8794"), 0.8f), range: 16);
        }
        else if (look.Gear.HasFlag(Gear.TourFlag))
        {
            // the guide's flag: a short pole held up with a pennant in the company colour
            Part(tool, CylM(0.008f, 0.85f, -1, 6), new Vector3(0, -0.3f, 0.02f), Models.Mat(new Color("#d9dce0"), 0.3f, 0.7f), range: 40);
            Part(tool, BoxM(new Vector3(0.006f, 0.17f, 0.25f)), new Vector3(0, -0.62f, 0.15f), Models.Mat(CompanyColor ?? Brand.Cooling, 0.7f), range: 40);
            Part(tool, BallM(0.016f), new Vector3(0, -0.73f, 0.02f), Models.Mat(new Color("#d9dce0"), 0.3f, 0.7f), range: 30);
        }
        else if (look.Gear.HasFlag(Gear.Crate))
        {
            // a wooden crate full of tomatoes, carried at the side by its handle
            var wood = Models.Mat(new Color("#b88a55"), 0.75f);
            Part(tool, BoxM(new Vector3(0.3f, 0.018f, 0.42f)), new Vector3(0.05f, -0.06f, 0.06f), wood, range: 30);
            for (var side = -1; side <= 1; side += 2)
            {
                Part(tool, BoxM(new Vector3(0.012f, 0.14f, 0.42f)), new Vector3(0.05f + side * 0.145f, 0.01f, 0.06f), wood, range: 30);
                Part(tool, BoxM(new Vector3(0.3f, 0.14f, 0.012f)), new Vector3(0.05f, 0.01f, 0.06f + side * 0.205f), wood, range: 30);
            }
            var red = Models.Mat(new Color("#d8321f"), 0.35f);
            for (var i = 0; i < 12; i++)
                Part(tool, BallM(0.042f), new Vector3(0.05f + ((i % 3) - 1) * 0.09f, 0.04f + (i % 2) * 0.02f, 0.06f + ((i / 3) - 1.5f) * 0.1f), red, range: 20);
        }
        else if (look.Gear.HasFlag(Gear.Camera))
        {
            Part(tool, BoxM(new Vector3(0.09f, 0.085f, 0.14f)), new Vector3(0, 0.08f, 0.03f), Models.Mat(new Color("#1b1d20"), 0.45f), range: 30);
            Part(tool, CylM(0.035f, 0.09f, -1, 12), new Vector3(0, 0.08f, 0.13f), Models.Mat(new Color("#24272b"), 0.3f, 0.3f), new Vector3(90, 0, 0), range: 30);
        }
        else
        {
            Box(tool, new Vector3(0, 0.17f, 0), new Vector3(0.12f, 0.16f, 0.3f), role == Role.Engineer ? Brand.Fiber : new Color("#c23b2f"));
            Box(tool, new Vector3(0, 0.07f, 0), new Vector3(0.03f, 0.05f, 0.14f), new Color("#2b3036"));
        }
        tool.Visible = look.Gear.HasFlag(Gear.Bucket) || look.Gear.HasFlag(Gear.Clipboard) || look.Gear.HasFlag(Gear.TourFlag) || look.Gear.HasFlag(Gear.Camera) || look.Gear.HasFlag(Gear.Crate) || role is Role.Builder or Role.Engineer
            || role == Role.Staff && id >= 0 && id < Simulation.ExecEmpBase && staff is StaffRole.Electrical or StaffRole.Cooling or StaffRole.GeneratorTech or StaffRole.NetworkEng or StaffRole.RemoteHands;
    }
}
