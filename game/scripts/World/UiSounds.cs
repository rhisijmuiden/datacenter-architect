using System;
using DatacenterArchitect.Core;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Small interface sounds, generated in code like the ambience (no audio files):
/// a soft click for buttons and a two-tone chime for notifications. Both play on the Interface bus.
/// </summary>
public partial class UiSounds : Node
{
    public static UiSounds Instance { get; private set; }
    AudioStreamPlayer _click, _chime, _beep, _alarm, _gong;
    ulong _lastChime;

    public override void _Ready()
    {
        Instance = this;
        _click = new AudioStreamPlayer { Stream = Tone(new[] { 1800f }, 0.035f, 0.35f), Bus = AudioMixer.Interface, MaxPolyphony = 3 };
        _chime = new AudioStreamPlayer { Stream = Tone(new[] { 880f, 1320f }, 0.32f, 0.22f), Bus = AudioMixer.Interface };
        // badge reader: two short high beeps
        _beep = new AudioStreamPlayer { Stream = Tone(new[] { 2300f, 2300f }, 0.18f, 0.18f), Bus = AudioMixer.Interface };
        // grid failure alarm: a falling two-tone, three times
        _alarm = new AudioStreamPlayer { Stream = Tone(new[] { 988f, 698f, 988f, 698f, 988f, 698f }, 1.5f, 0.24f), Bus = AudioMixer.Interface };
        // hosting phase C: the gong on the support floor, a long shimmering metallic crash
        _gong = new AudioStreamPlayer { Stream = GongSound(), Bus = AudioMixer.Interface };
        AddChild(_click); AddChild(_chime); AddChild(_beep); AddChild(_alarm); AddChild(_gong);
        // every button in the game clicks, including the ones created later
        GetTree().NodeAdded += OnNodeAdded;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        GetTree().NodeAdded -= OnNodeAdded;
    }

    void OnNodeAdded(Node n)
    {
        if (n is BaseButton b) b.Pressed += Click;
        else if (n is Slider sl) sl.DragEnded += _ => Click();
    }

    public void Click()
    {
        if (AppSettings.Instance.ClickSounds && IsInsideTree()) _click.Play();
    }

    public void Beep()
    {
        if (IsInsideTree()) _beep.Play();
    }

    /// <summary>The grid failure alarm (with notification sounds on).</summary>
    public void Alarm()
    {
        if (!AppSettings.Instance.NotificationSounds || !IsInsideTree()) return;
        _lastChime = Time.GetTicksMsec();
        _alarm.Play();
    }

    /// <summary>The gong (with notification sounds on); louder close by.</summary>
    public void Gong(float volume = 1f)
    {
        if (!AppSettings.Instance.NotificationSounds || !IsInsideTree()) return;
        _lastChime = Time.GetTicksMsec();
        _gong.VolumeDb = Mathf.LinearToDb(Mathf.Clamp(volume, 0.05f, 1f));
        _gong.Play();
    }

    /// <summary>A struck gong: inharmonic partials that bloom and beat against each other, with a slow fade.</summary>
    static AudioStreamWav GongSound()
    {
        const int rate = 22050;
        const float seconds = 4f;
        var n = (int)(rate * seconds);
        var data = new byte[n * 2];
        var partials = new (float f, float a, float decay)[] { (98f, 1f, 0.9f), (151f, 0.6f, 1.1f), (243f, 0.55f, 1.4f), (338f, 0.4f, 1.9f), (467f, 0.3f, 2.4f), (612f, 0.22f, 3.2f), (871f, 0.12f, 4.5f) };
        for (var i = 0; i < n; i++)
        {
            var t = i / (float)rate;
            var v = 0.0;
            foreach (var (f, a, decay) in partials)
            {
                // the higher partials bloom a moment after the strike, the shimmer of a real gong
                var bloom = 1 - MathF.Exp(-t * 6f / (1 + f / 300f));
                v += a * bloom * MathF.Exp(-t * decay) * Math.Sin(2 * Math.PI * f * t + 0.4 * Math.Sin(2 * Math.PI * 3.1 * t));
            }
            var strike = MathF.Exp(-t * 60f) * (float)Math.Sin(2 * Math.PI * 1900 * t) * 0.3f;
            var env = Math.Min(1f, t * 300f);
            var sample = (short)Math.Clamp((v * 0.28 + strike) * env * short.MaxValue, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(sample & 0xff); data[i * 2 + 1] = (byte)((sample >> 8) & 0xff);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false, Data = data };
    }

    public void Chime()
    {
        if (!AppSettings.Instance.NotificationSounds || !IsInsideTree()) return;
        // several messages in the same frame give one chime
        var now = Time.GetTicksMsec();
        if (now - _lastChime < 400) return;
        _lastChime = now;
        _chime.Play();
    }

    /// <summary>A short tone (or a rising sequence of tones) with a quick attack and an exponential fade.</summary>
    public static AudioStreamWav Tone(float[] freqs, float seconds, float gain)
    {
        const int rate = 22050;
        var per = (int)(rate * seconds / freqs.Length);
        var data = new byte[per * freqs.Length * 2];
        var phase = 0.0;
        for (var f = 0; f < freqs.Length; f++)
            for (var i = 0; i < per; i++)
            {
                var t = i / (float)rate;
                phase += 2 * Math.PI * freqs[f] / rate;
                var env = Math.Min(1f, t * 400f) * MathF.Exp(-t * (freqs.Length > 1 ? 9f : 70f));
                var v = (float)(Math.Sin(phase) + 0.25 * Math.Sin(phase * 2)) * env * gain;
                var sample = (short)Math.Clamp(v * short.MaxValue, short.MinValue, short.MaxValue);
                var idx = (f * per + i) * 2;
                data[idx] = (byte)(sample & 0xff); data[idx + 1] = (byte)((sample >> 8) & 0xff);
            }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false, Data = data };
    }
}
