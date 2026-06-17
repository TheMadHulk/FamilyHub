namespace FamilyHub.Infrastructure.Weather;

public static class WeatherCodes
{
    public static (string Summary, string Kind) Describe(int code) =>
        code switch
        {
            0 => ("Sunny", "sunny"),
            1 => ("Mainly clear", "sunny"),
            2 => ("Partly cloudy", "partly-cloudy"),
            3 => ("Overcast", "cloudy"),
            45 or 48 => ("Foggy", "fog"),
            51 or 53 or 55 => ("Drizzle", "drizzle"),
            56 or 57 => ("Freezing drizzle", "rain"),
            61 or 63 or 65 => ("Rain", "rain"),
            66 or 67 => ("Freezing rain", "rain"),
            71 or 73 or 75 => ("Snow", "snow"),
            77 => ("Snow grains", "snow"),
            80 or 81 or 82 => ("Rain showers", "rain"),
            85 or 86 => ("Snow showers", "snow"),
            95 => ("Thunderstorm", "thunder"),
            96 or 99 => ("Thunderstorm with hail", "thunder"),
            _ => ("Weather", "cloudy")
        };

    public static bool IsWindy(double? windSpeedKmh) => windSpeedKmh is >= 30;
}
