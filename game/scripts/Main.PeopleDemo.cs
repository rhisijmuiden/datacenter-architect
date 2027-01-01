using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>
/// Screenshot flag --people-demo desk|table|rack|carry|lift|break|ride [seconds]: people close up at their work, in the demo
/// buildings with the real furniture and racks, to judge the animation clips (tools/models/blender/people_anims.py).
/// The optional seconds shift every figure's clip, for a strip of pictures. --people-cam yaw,pitch,distance,x,y,z looks from elsewhere.
/// </summary>
public partial class Main
{
    void PeopleDemo(string[] args)
    {
        var at = Array.IndexOf(args, "--people-demo");
        var view = at + 1 < args.Length ? args[at + 1] : "desk";
        var shift = at + 2 < args.Length && float.TryParse(args[at + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out var sv) ? sv : 0f;
        StartGame(view is "desk" or "table" ? Demo.Office() : Demo.Build(), false);
        _state.Options.Events = false;
        _speed = 0;
        SetView(0, false);
        var s = _state;
        const int team = Simulation.TeamEmpBase;

        PersonFigure Put(Role role, int id, StaffRole staff, Vector3 pos, float yaw, PersonPose pose, float speed, float time, string prop = null, float scoot = 0)
        {
            var f = (PersonFigure)World.Models.Person(role, id, staff);
            f.Position = pos; f.Rotation = new Vector3(0, yaw, 0);
            _world.AddChild(f);
            if (prop != null && f.GetNodeOrNull<Node3D>(prop) is { } p) p.Visible = true;
            if (prop != null && f.Tool != null) f.Tool.Visible = false;
            var m = new Motion { Pose = pose, Speed = speed, Detail = true, Scoot = scoot };
            for (var t = 0f; t < 2f + time + shift; t += 1 / 30f) f.Animate(1 / 30f, m);
            return f;
        }
        static float Yaw(int rot) => -Mathf.Pi / 2 * rot;
        static Vector3 Ahead(int rot) => new Basis(Vector3.Up, Yaw(rot)) * Vector3.Back;

        switch (view)
        {
            case "desk":
            case "table":
                {
                    // chairs that look at a desk (or a meeting table), the row with the most of them
                    var want = view == "desk" ? ObjKind.Desk : ObjKind.MeetingTable;
                    var chairs = new List<PlacedObject>();
                    foreach (var c in s.Objects.Where(o => o.Kind == ObjKind.Chair && o.Floor == 0))
                    {
                        var d = Ahead(c.Rot);
                        if (s.ObjectAt(c.X + Mathf.RoundToInt(d.X), c.Z + Mathf.RoundToInt(d.Z), 0)?.Kind == want) chairs.Add(c);
                    }
                    var row = chairs.GroupBy(c => (c.Z, c.Rot)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Z).First().OrderBy(c => c.X).Take(3).ToList();
                    var i = 0;
                    foreach (var c in row)
                    {
                        Put(Role.Staff, team + 3 + i * 5, StaffRole.Helpdesk, new Vector3(c.X + 0.5f, WorldView.Base(0), c.Z + 0.5f), Yaw(c.Rot), view == "desk" ? PersonPose.Type : PersonPose.Sit, 0, i * 2.3f, null, view == "desk" ? 0.26f : 0);
                        i++;
                    }
                    var mid = new Vector3((row[0].X + row[^1].X) / 2f + 0.5f, 0.85f, row[0].Z + 0.5f) + Ahead(row[0].Rot) * 0.4f;
                    GD.Print($"people demo: {row.Count} seats {string.Join(' ', row.Select(c => $"{c.X},{c.Z} r{c.Rot}"))}");
                    _cam.SetView(Yaw(row[0].Rot) + Mathf.Pi + (view == "desk" ? 2.0f : -1.75f), view == "desk" ? 0.38f : 0.25f, 3.9f, mid);
                    break;
                }
            case "rack":
                {
                    // three people at the fronts of a row that looks out on an open aisle
                    var racks = s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Floor == 0).ToList();
                    var row = racks.GroupBy(o => (o.Z, o.Rot)).Where(g => g.Count() >= 3 && g.Key.Rot == 0).OrderByDescending(g => g.Key.Z).First();
                    var list = row.OrderBy(o => o.X).ToList();
                    var who = new[] { StaffRole.NetworkEng, StaffRole.Electrical, StaffRole.RemoteHands };
                    for (var i = 0; i < 3; i++)
                    {
                        var o = list[i];
                        var d = Ahead(o.Rot);
                        var f = Put(Role.Staff, 101 + i * 7, who[i], new Vector3(o.X + 0.5f, WorldView.Base(0), o.Z + 0.5f) + d, Yaw(o.Rot) + Mathf.Pi, PersonPose.Work, 0, i * 7.5f);
                        if (f.Tool != null) f.Tool.Visible = false;
                    }
                    var mid = new Vector3(list[1].X + 0.5f, 1f, list[1].Z + 0.5f) + Ahead(list[0].Rot) * 0.9f;
                    GD.Print($"people demo: rack row z {row.Key.Z} rot {row.Key.Rot} x {list[0].X}..{list[^1].X}");
                    _cam.SetView(Yaw(list[0].Rot) + 1.42f, 0.2f, 3.3f, mid);
                    break;
                }
            case "carry":
                {
                    var dock = s.Rooms.First(r => r.Type == RoomType.LoadingDock);
                    var c = new Vector3(dock.X + dock.W / 2f + 1.1f, WorldView.Base(0), dock.Z + dock.D / 2f + 1.5f);
                    Put(Role.Builder, 21, default, c + new Vector3(-1.9f, 0, 0), Mathf.Pi + 0.2f, PersonPose.Carry, 1.25f, 0.1f, "Crate");
                    Put(Role.Visitor, 45, default, c + new Vector3(-0.3f, 0, -0.5f), Mathf.Pi + 0.2f, PersonPose.Push, 1.1f, 0.35f, "Cart");
                    Put(Role.Staff, 24, StaffRole.Electrical, c + new Vector3(1.4f, 0, 0), Mathf.Pi + 0.2f, PersonPose.Reel, 1.1f, 0.6f, "ReelP");
                    _cam.SetView(Mathf.Pi - 0.55f, 0.28f, 4.6f, c + new Vector3(0, 0.85f, 0.2f));
                    break;
                }
            case "lift":
            case "break":
            case "ride":
                {
                    // lift: four moments of picking up a crate and two of putting it down; break: coffee and a chat; ride: a bike
                    var dock = s.Rooms.First(r => r.Type == RoomType.LoadingDock);
                    var c = new Vector3(dock.X + dock.W / 2f + 0.9f, WorldView.Base(0), dock.Z + dock.D / 2f + 1.5f);
                    for (var i = 0; i < (view == "lift" ? 5 : view == "break" ? 4 : 2); i++)
                    {
                        var pos = c + new Vector3((i - 1.5f) * 1.05f, 0, 0);
                        if (view == "break") Put(Role.Staff, team + 7 + i * 3, StaffRole.Helpdesk, pos, Mathf.Pi + (i % 2 == 0 ? -0.9f : 0.9f), i % 2 == 0 ? PersonPose.Sip : PersonPose.Talk, 0, i * 1.3f);
                        else if (view == "ride")
                        {
                            var f = Put(Role.Staff, team + 7 + i * 3, StaffRole.Helpdesk, pos, Mathf.Pi + 0.9f, PersonPose.Ride, 3, i * 0.3f);
                            Assets.Place(f, "made/bicycle_a.glb", Vector3.Zero, 1, 0, World.Models.MadeMat);
                        }
                        else
                        {
                            var f = Put(Role.Builder, 21 + i, default, pos, Mathf.Pi - 0.9f, i < 3 ? PersonPose.Idle : PersonPose.Carry, 0, 0, "Crate");
                            var m = new Motion { Pose = i < 3 ? PersonPose.Carry : PersonPose.Work, Detail = true, Lifts = true };
                            for (var t = 0f; t < 0.3f + 0.25f * (i % 3) + shift; t += 1 / 30f) f.Animate(1 / 30f, m);
                        }
                    }
                    _cam.SetView(Mathf.Pi - 0.3f, 0.2f, 4.4f, c + new Vector3(0, 0.85f, 0));
                    break;
                }
        }
        var cami = Array.IndexOf(args, "--people-cam");
        if (cami >= 0 && cami + 1 < args.Length)
        {
            var v = args[cami + 1].Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            _cam.SetView(v[0], v[1], v[2], new Vector3(v[3], v[4], v[5]));
        }
    }
}
