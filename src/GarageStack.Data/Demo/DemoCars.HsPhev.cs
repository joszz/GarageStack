using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

internal static partial class DemoCars
{
    // Where the HS stands overnight, in Utrecht.
    private static readonly (double Lat, double Lon) HsHome = (52.0934, 5.0960);

    /// <summary>
    /// The MG HS plug-in hybrid: parked at home in Utrecht and plugged in, waiting for its charging
    /// schedule. It drives on its small battery around town and on fuel further out, charges at
    /// home every evening on a slower wall box and never at a fast charger, and has no tyre trouble.
    /// </summary>
    public static DemoCar HsPhev { get; } = new()
    {
        Vehicle = DemoVehicleRepository.SecondDemoVehicle,
        Seed = 7,
        // The plug-in hybrid sends no distance since the last charge or for the day, so the dashboard shows them worked out.
        ReportsDistanceSinceCharge = false,
        ReportsDayDistance = false,
        // Nor a live electric range, like the HS in #570, so the dashboard shows it estimated.
        ReportsLiveElectricRange = false,
        Home = HsHome,
        CurrentOdometerKm = 18243,
        CapacityKwh = 24.7,
        FullBatteryRangeKm = 100.0,
        NominalVoltage = 352.0,
        KwhPerKmMin = 0.19,
        KwhPerKmMax = 0.23,
        // A plug-in hybrid charges whenever it can, all the way.
        ChargeBelowPercent = 90,
        ChargeTargetPercent = 100,
        // Like the HS in #570, it often charges on a timer unread, which the history rebuilds.
        UnseenChargeEvery = 3,
        HomeChargerKw = 3.6,
        FuelTankLitres = 37,
        LitresPer100Km = 6.8,
        ElectricFirst = true,
        CommuteKm = (9, 13),
        OutingKm = (20, 90),
        FrontTyreBar = 2.6,
        RearTyreBar = 2.5,
        AuxBatteryVolts = 12.4,
        // A 12 V battery on its way out: three weeks of sinking, down past the warning level on
        // cold nights, for the 12 V history to show what that looks like.
        AuxBatteryWeakeningDays = 21,
        ChargingSchedule = ("23:00", "06:00"),
        BuildTrips = HsPhevTrips,
        // The latest trips are left unclassified this time, the oldest classified.
        Purposes = new Dictionary<long, TripPurpose>
        {
            [101] = TripPurpose.Business,
            [102] = TripPurpose.Business,
            [103] = TripPurpose.Private,
            [104] = TripPurpose.Private,
            [105] = TripPurpose.Business,
            [106] = TripPurpose.Business,
            [107] = TripPurpose.Private,
            [108] = TripPurpose.Private,
            [109] = TripPurpose.Commute,
            [110] = TripPurpose.Commute,
            [111] = TripPurpose.Private,
            [112] = TripPurpose.Private,
        },
        Notes = new Dictionary<long, string>
        {
            [105] = "Supplier visit",
            [111] = "Cheese market",
        },
        Favourites = new HashSet<long> { 111 },
        FavouriteRoutes =
        [
            new("Home to work in Zeist", HsHome, (52.0894, 5.2324)),
            new("Home to Amersfoort", HsHome, (52.1561, 5.3878)),
        ],
        // The trip to the tennis club in Houten is private by the place; the way on from there to
        // the city centre ends at no saved place, and the way home from the city centre ends at
        // home, which has no purpose: both stay unclassified.
        Places =
        [
            new(CommutePlaceKind.Home, null, HsHome),
            new(CommutePlaceKind.Work, "Office Zeist", (52.0894, 5.2324)),
            new(CommutePlaceKind.Other, "Tennis club", (52.0285, 5.1681), TripPurpose.Private),
        ],
        // A plug-in hybrid's counter is the battery's kWh: between 18.0 and 22.9 per 100 km by trip.
        CounterPer100Km = id => 18.0 + id * 7 % 50 / 10.0,
    };

    // Its own trips, numbered from 101 so they never pass for the ZS's: out and back from home, the
    // last one bringing it home, where it stands now.
    private static List<TripDto> HsPhevTrips(DateTime now)
    {
        var today = now.Date;
        return
        [
            // All waypoints sourced from OSRM road routing, so the coordinates follow real roads.
            // Utrecht to Amersfoort and back.
            DemoTrips.Trip(today.AddDays(-33).AddHours(8), id: 101,
            [
                (52.0934, 5.0960, 25),
                (52.1009, 5.1135, 30),
                (52.1027, 5.1357, 40),
                (52.0957, 5.1579, 85),
                (52.0925, 5.1765, 80),
                (52.0951, 5.2060, 100),
                (52.1038, 5.2363, 100),
                (52.1066, 5.2613, 100),
                (52.1132, 5.2907, 100),
                (52.1167, 5.3208, 100),
                (52.1249, 5.3476, 100),
                (52.1309, 5.3770, 100),
                (52.1388, 5.4041, 80),
                (52.1557, 5.4178, 80),
                (52.1581, 5.4059, 40),
                (52.1561, 5.3878, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-33).AddHours(15), id: 102,
            [
                (52.1561, 5.3878, 25),
                (52.1461, 5.3889, 40),
                (52.1331, 5.3906, 80),
                (52.1274, 5.3593, 100),
                (52.1209, 5.3348, 100),
                (52.1159, 5.3071, 100),
                (52.1095, 5.2733, 100),
                (52.1049, 5.2506, 100),
                (52.1030, 5.2213, 100),
                (52.0928, 5.1989, 80),
                (52.0930, 5.1699, 80),
                (52.1034, 5.1516, 60),
                (52.1057, 5.1211, 40),
                (52.0965, 5.1092, 25),
                (52.0934, 5.0960, 25),
            ]),
            // Nieuwegein and back.
            DemoTrips.Trip(today.AddDays(-27).AddHours(10), id: 103,
            [
                (52.0934, 5.0960, 25),
                (52.0862, 5.0995, 40),
                (52.0792, 5.0826, 40),
                (52.0755, 5.0734, 85),
                (52.0630, 5.0686, 80),
                (52.0506, 5.0644, 80),
                (52.0353, 5.0638, 80),
                (52.0248, 5.0635, 80),
                (52.0273, 5.0674, 55),
                (52.0298, 5.0808, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-27).AddHours(12), id: 104,
            [
                (52.0298, 5.0808, 25),
                (52.0275, 5.0676, 60),
                (52.0387, 5.0643, 80),
                (52.0506, 5.0647, 80),
                (52.0617, 5.0687, 80),
                (52.0740, 5.0738, 80),
                (52.0803, 5.0885, 40),
                (52.0892, 5.0829, 40),
                (52.0934, 5.0960, 25),
            ]),
            // Den Bosch and back: far enough to run the battery flat and go on on fuel.
            DemoTrips.Trip(today.AddDays(-22).AddHours(7), id: 105,
            [
                (52.0934, 5.0960, 25),
                (52.0802, 5.0726, 70),
                (52.0493, 5.0644, 100),
                (52.0174, 5.0671, 100),
                (51.9869, 5.0850, 100),
                (51.9602, 5.1189, 100),
                (51.9375, 5.1542, 100),
                (51.9079, 5.1826, 100),
                (51.8802, 5.2071, 100),
                (51.8509, 5.2337, 100),
                (51.8234, 5.2590, 100),
                (51.7907, 5.2579, 100),
                (51.7622, 5.2777, 100),
                (51.7357, 5.3076, 80),
                (51.7183, 5.2958, 40),
                (51.6900, 5.3038, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-22).AddHours(16), id: 106,
            [
                (51.6900, 5.3038, 25),
                (51.7182, 5.3008, 75),
                (51.7331, 5.3110, 80),
                (51.7603, 5.2806, 100),
                (51.7880, 5.2579, 100),
                (51.8203, 5.2598, 100),
                (51.8499, 5.2350, 100),
                (51.8783, 5.2091, 100),
                (51.9086, 5.1825, 100),
                (51.9351, 5.1584, 100),
                (51.9589, 5.1206, 100),
                (51.9855, 5.0879, 100),
                (52.0148, 5.0691, 100),
                (52.0469, 5.0646, 80),
                (52.0781, 5.0761, 60),
                (52.0934, 5.0960, 25),
            ]),
            // Hilversum and back.
            DemoTrips.Trip(today.AddDays(-15).AddHours(9), id: 107,
            [
                (52.0934, 5.0960, 25),
                (52.1013, 5.0870, 40),
                (52.1131, 5.1057, 40),
                (52.1199, 5.1228, 55),
                (52.1201, 5.1453, 100),
                (52.1291, 5.1501, 80),
                (52.1436, 5.1596, 80),
                (52.1586, 5.1686, 80),
                (52.1736, 5.1775, 80),
                (52.1887, 5.1857, 80),
                (52.2032, 5.1957, 80),
                (52.2156, 5.1902, 40),
                (52.2236, 5.1766, 20),
            ]),
            DemoTrips.Trip(today.AddDays(-15).AddHours(13), id: 108,
            [
                (52.2236, 5.1766, 20),
                (52.2137, 5.1958, 40),
                (52.1998, 5.1911, 85),
                (52.1841, 5.1838, 80),
                (52.1678, 5.1736, 80),
                (52.1529, 5.1646, 80),
                (52.1363, 5.1545, 80),
                (52.1227, 5.1460, 75),
                (52.1197, 5.1237, 55),
                (52.1138, 5.1062, 40),
                (52.1020, 5.0875, 40),
                (52.0934, 5.0960, 25),
            ]),
            // To work in Zeist and back.
            DemoTrips.Trip(today.AddDays(-10).AddHours(7), id: 109,
            [
                (52.0934, 5.0960, 25),
                (52.0966, 5.1130, 25),
                (52.1060, 5.1153, 40),
                (52.1028, 5.1346, 40),
                (52.0960, 5.1444, 55),
                (52.1000, 5.1635, 65),
                (52.1030, 5.1824, 65),
                (52.1025, 5.2021, 65),
                (52.0950, 5.2179, 40),
                (52.0894, 5.2324, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-10).AddHours(16), id: 110,
            [
                (52.0894, 5.2324, 25),
                (52.0941, 5.2197, 40),
                (52.1015, 5.2051, 60),
                (52.1026, 5.1859, 65),
                (52.1008, 5.1665, 65),
                (52.0967, 5.1471, 55),
                (52.0952, 5.1293, 35),
                (52.0995, 5.1173, 25),
                (52.0928, 5.1042, 40),
                (52.0934, 5.0960, 25),
            ]),
            // Gouda and back.
            DemoTrips.Trip(today.AddDays(-6).AddHours(10), id: 111,
            [
                (52.0934, 5.0960, 25),
                (52.0801, 5.0868, 40),
                (52.0698, 5.0706, 80),
                (52.0722, 5.0354, 100),
                (52.0795, 4.9965, 100),
                (52.0806, 4.9604, 100),
                (52.0788, 4.9262, 100),
                (52.0700, 4.8926, 100),
                (52.0700, 4.8523, 100),
                (52.0653, 4.8181, 100),
                (52.0660, 4.7821, 100),
                (52.0666, 4.7455, 100),
                (52.0511, 4.7185, 80),
                (52.0345, 4.6926, 80),
                (52.0181, 4.6834, 40),
                (52.0108, 4.7101, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-6).AddHours(15), id: 112,
            [
                (52.0108, 4.7101, 25),
                (52.0194, 4.6835, 40),
                (52.0366, 4.6984, 80),
                (52.0531, 4.7221, 80),
                (52.0668, 4.7509, 100),
                (52.0649, 4.7910, 100),
                (52.0664, 4.8266, 100),
                (52.0693, 4.8619, 100),
                (52.0705, 4.8994, 100),
                (52.0799, 4.9326, 100),
                (52.0804, 4.9745, 100),
                (52.0752, 5.0148, 100),
                (52.0693, 5.0531, 80),
                (52.0659, 5.0705, 65),
                (52.0808, 5.0904, 40),
                (52.0934, 5.0960, 25),
            ]),
            // Houten, on into the city centre, and home the next morning.
            DemoTrips.Trip(today.AddDays(-2).AddHours(17), id: 113,
            [
                (52.0934, 5.0960, 25),
                (52.0849, 5.0977, 40),
                (52.0731, 5.0979, 40),
                (52.0611, 5.1066, 40),
                (52.0567, 5.1200, 65),
                (52.0530, 5.1418, 65),
                (52.0386, 5.1393, 70),
                (52.0257, 5.1317, 65),
                (52.0248, 5.1516, 55),
                (52.0285, 5.1681, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-2).AddHours(19), id: 114,
            [
                (52.0285, 5.1681, 25),
                (52.0248, 5.1518, 55),
                (52.0267, 5.1346, 65),
                (52.0406, 5.1402, 80),
                (52.0540, 5.1446, 80),
                (52.0679, 5.1479, 80),
                (52.0796, 5.1603, 80),
                (52.0932, 5.1610, 80),
                (52.0904, 5.1465, 50),
                (52.0954, 5.1324, 35),
                (52.0907, 5.1216, 25),
            ]),
            DemoTrips.Trip(today.AddDays(-1).AddHours(9), id: 115,
            [
                (52.0907, 5.1216, 25),
                (52.0928, 5.1277, 25),
                (52.0980, 5.1270, 25),
                (52.0995, 5.1184, 25),
                (52.0973, 5.1098, 25),
                (52.0930, 5.1047, 40),
                (52.0938, 5.0943, 40),
                (HsHome.Lat, HsHome.Lon, 20),
            ]),
        ];
    }
}
