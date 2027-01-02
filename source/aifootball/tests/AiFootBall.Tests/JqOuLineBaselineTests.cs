using AiFootBall.Core.Models;
using AiFootBall.Sources;
using Xunit;

namespace AiFootBall.Tests;

public sealed class JqOuLineBaselineTests
{
    [Theory]
    [InlineData(null, "none", "2")]
    [InlineData(0.0, "none", "2")]
    [InlineData(2.0, "<2.25", "1")]
    [InlineData(2.25, "2.25-2.75", "2")]
    [InlineData(2.50, "2.25-2.75", "2")]
    [InlineData(2.75, "2.75-3.25", "3")]
    [InlineData(3.00, "2.75-3.25", "3")]
    [InlineData(3.25, ">=3.25", "3")]
    [InlineData(3.75, ">=3.25", "3")]
    public void BucketAndTopOption_MatchEmpiricalDistributions(double? line, string expectedBucket, string expectedTop)
    {
        decimal? d = line.HasValue ? (decimal)line.Value : null;
        Assert.Equal(expectedBucket, JqOuLineBaseline.BucketName(d));
        Assert.Equal(expectedTop, JqOuLineBaseline.TopOptionCode(d));
    }

    [Fact]
    public void Pct_ClampsSevenPlus_AndFallsBackToJqAll()
    {
        Assert.Equal(22.31m, OptionBaseline.JqByOuLine(null, "2"));
        Assert.Equal(3.86m, OptionBaseline.JqByOuLine(null, "7"));
        Assert.Equal(3.86m, OptionBaseline.JqByOuLine(null, "9"));
        Assert.Equal(26.57m, OptionBaseline.JqByOuLine(3.00m, "3"));
        Assert.Equal(19.43m, OptionBaseline.JqByOuLine(3.00m, "2"));
        Assert.Null(OptionBaseline.JqByOuLine(2.50m, "invalid"));
        Assert.Null(OptionBaseline.JqByOuLine(2.50m, "-1"));
    }
}
