using Godot;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Build controls: the floors field lets go of the keyboard, and a held drag pans at the edges of the world area.</summary>
public static partial class TestRunner
{
    static void BuildInputTests()
    {
        static InputEventKey Key(Godot.Key k, bool ctrl = false) => new() { Keycode = k, Pressed = true, CtrlPressed = ctrl };
        // digits and editing keys stay in the floors field; camera and tool keys leave it
        Check(Hud.FieldKey(Key(Godot.Key.Key3)) && Hud.FieldKey(Key(Godot.Key.Kp2)) && Hud.FieldKey(Key(Godot.Key.Backspace)), "digits and backspace go into the floors field");
        Check(!Hud.FieldKey(Key(Godot.Key.W)) && !Hud.FieldKey(Key(Godot.Key.A)) && !Hud.FieldKey(Key(Godot.Key.S)) && !Hud.FieldKey(Key(Godot.Key.D)), "WASD never go into the floors field");
        Check(!Hud.FieldKey(Key(Godot.Key.R)) && !Hud.FieldKey(Key(Godot.Key.Q)) && !Hud.FieldKey(Key(Godot.Key.E)) && !Hud.FieldKey(Key(Godot.Key.Space)), "turn, rotate and pause keys go to the game");
        Check(!Hud.FieldKey(Key(Godot.Key.Enter)) && !Hud.FieldKey(Key(Godot.Key.Escape)), "Enter and Esc end typing");
        Check(Hud.FieldKey(Key(Godot.Key.V, true)) && !Hud.FieldKey(Key(Godot.Key.S, true)), "paste stays in the field, Ctrl+S saves the game");

        // a real field: W lets go of the keyboard and never lands in the text; digits + Enter set the floors and let go
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var box = new SpinBox { MinValue = 1, MaxValue = 4, Value = 1 };
        root.AddChild(box);
        Hud.KeepKeysForWorld(box);
        var edit = box.GetLineEdit();
        edit.GrabFocus();
        var w = Key(Godot.Key.W); w.Unicode = 'w';
        root.PushInput(w);
        Check(!edit.HasFocus() && !edit.Text.Contains('w') && box.Value == 1, "W leaves the floors field without typing in it");
        edit.GrabFocus();
        edit.Text = "3";
        root.PushInput(Key(Godot.Key.Enter));
        Check(!edit.HasFocus() && box.Value == 3, "Enter sets the typed floors and lets go");
        edit.GrabFocus();
        box.Value = 2;
        Check(!edit.HasFocus(), "an arrow click lets go of the field");
        box.QueueFree();

        // edge panning while a drag is held: nothing in the middle, full speed at and past the edges
        var area = new Rect2(84, 0, 1836, 900);
        Check(Main.EdgePan(new Vector2(1000, 450), area, 40) == Vector2.Zero, "no panning in the middle of the screen");
        Check(Main.EdgePan(new Vector2(1919, 450), area, 40) is { X: > 0.9f, Y: 0 }, "right edge pans right");
        Check(Main.EdgePan(new Vector2(90, 450), area, 40).X < -0.5f, "next to the rail pans left");
        Check(Main.EdgePan(new Vector2(1000, 2), area, 40).Y < -0.9f, "top edge pans up (away from the camera)");
        Check(Main.EdgePan(new Vector2(1000, 1000), area, 40).Y >= 1, "over the build bar keeps pulling down");
        var half = Main.EdgePan(new Vector2(1000, 880), area, 40).Y;
        Check(half > 0.3f && half < 0.7f, "the pull grows towards the edge");
    }
}
