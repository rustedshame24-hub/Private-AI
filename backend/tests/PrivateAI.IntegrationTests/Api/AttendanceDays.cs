using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>Days of fictional employees as the HR system's REST API gives them, for the attendance file of customers/demo.</summary>
internal static class AttendanceDays
{
    public static RestRow Present(string nik, string name, string department, DateOnly day, TimeOnly clockIn, TimeOnly clockOut) =>
        new(new Dictionary<string, object> { ["nik"] = nik, ["nama"] = name, ["dept"] = department, ["tgl"] = day, ["in"] = clockIn, ["out"] = clockOut, ["status"] = "Hadir" });

    public static RestRow Sick(string nik, string name, string department, DateOnly day) =>
        new(new Dictionary<string, object> { ["nik"] = nik, ["nama"] = name, ["dept"] = department, ["tgl"] = day, ["status"] = "Sakit" });
}
