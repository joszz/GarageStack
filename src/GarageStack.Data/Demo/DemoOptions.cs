using GarageStack.Core.Configuration;
using GarageStack.Core.Models;
using Microsoft.Extensions.Configuration;

namespace GarageStack.Data.Demo;

/// <summary>
/// What the demo shows beyond its one car, read from configuration as DEMO_MODE is.
/// DEMO_SECOND_VEHICLE=true adds a plug-in hybrid for trying the car picker; the public demo
/// leaves it off and keeps its one car. DEMO_WITHOUT_COUNTERS=true makes the ZS EV a car that sends
/// no distance and energy counters, as an MG4 EV Urban, so what GarageStack works out instead shows.
/// </summary>
public sealed record DemoOptions(bool SecondVehicle, bool WithoutCounters = false)
{
    public const string SecondVehicleKey = "DEMO_SECOND_VEHICLE";
    public const string WithoutCountersKey = "DEMO_WITHOUT_COUNTERS";

    public static DemoOptions From(IConfiguration configuration) =>
        new(configuration.SwitchOrDefault(SecondVehicleKey, fallback: false),
            configuration.SwitchOrDefault(WithoutCountersKey, fallback: false));

    /// <summary>
    /// The demo's cars: the ZS EV, and the plug-in hybrid when it is switched on. Copies of their
    /// own: the demo keeps a plate entered or a tailgate switched on in them, and another host in
    /// the same process, as the API tests start, must not see that.
    /// </summary>
    public IReadOnlyList<Vehicle> Vehicles { get; } =
        SecondVehicle
            ? [DemoVehicleRepository.NewDemoVehicle(), DemoVehicleRepository.NewSecondDemoVehicle()]
            : [DemoVehicleRepository.NewDemoVehicle()];
}
