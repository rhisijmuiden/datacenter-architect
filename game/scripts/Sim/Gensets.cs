using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace DatacenterArchitect.Sim;

/// <summary>
/// When the diesel generators run, for the world view (exhaust smoke, engine sound) and the grid-failure alarm.
/// They run in a city power cut while the backup power carries the site, and for a weekly test run (Monday 10:00-11:00,
/// looks and sound only: the test run costs nothing and changes no numbers).
/// </summary>
public partial class GameState
{
    /// <summary>The weekly no-load test run of the generators, Monday 10:00 to 11:00.</summary>
    [JsonIgnore] public bool GeneratorTestRun => Date.DayOfWeek == DayOfWeek.Monday && Date.Hour == 10;

    /// <summary>The generators carry the site in a power cut (they stop when the diesel runs out).</summary>
    [JsonIgnore] public bool OnGeneratorPower => GridDown && (Creative.NoPowerLimit || Infra.OnGenerators);

    /// <summary>Does this generator run right now?</summary>
    public bool GeneratorRuns(PlacedObject o) =>
        o.Kind == ObjKind.Generator && o.Status == ObjStatus.Live && !o.Broken && !IsPlanned(o) && (OnGeneratorPower || GeneratorTestRun);

    /// <summary>Generators that run right now.</summary>
    [JsonIgnore] public int GeneratorsRunning => Objects.Count(GeneratorRuns);

    /// <summary>Hours of diesel left in the current power cut (0 when the grid is up or there is no fuel).</summary>
    [JsonIgnore] public double FuelLeftHours => GridDown ? Math.Max(0, Infra.FuelHours - OutageElapsed) : 0;

    /// <summary>Hours until the grid comes back in the current power cut (0 when it is up).</summary>
    [JsonIgnore] public double GridBackInHours =>
        ActiveEvents.FirstOrDefault(e => e.Kind == EventKind.CityOutage && Hours < e.EndHour) is { } e ? Math.Max(0, e.EndHour - Hours) : 0;
}
