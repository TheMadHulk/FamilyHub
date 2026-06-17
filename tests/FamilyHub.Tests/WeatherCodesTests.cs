using FamilyHub.Infrastructure.Weather;

namespace FamilyHub.Tests;

public class WeatherCodesTests
{
    [Theory]
    [InlineData(0, "Sunny", "sunny")]
    [InlineData(61, "Rain", "rain")]
    [InlineData(95, "Thunderstorm", "thunder")]
    [InlineData(3, "Overcast", "cloudy")]
    public void Describe_MapsCodes(int code, string summary, string kind)
    {
        var (s, k) = WeatherCodes.Describe(code);
        Assert.Equal(summary, s);
        Assert.Equal(kind, k);
    }

    [Theory]
    [InlineData(25, false)]
    [InlineData(35, true)]
    public void IsWindy_UsesThreshold(double speed, bool expected)
    {
        Assert.Equal(expected, WeatherCodes.IsWindy(speed));
    }
}
