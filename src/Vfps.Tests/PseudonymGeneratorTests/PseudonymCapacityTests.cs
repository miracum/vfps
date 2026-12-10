using System.Globalization;
using Vfps.PseudonymGenerators;

namespace Vfps.Tests.PseudonymGeneratorTests;

public class PseudonymCapacityTests
{
    private static Data.Models.Namespace Namespace(PseudonymGenerationMethod method, uint length) =>
        new()
        {
            Name = "ns",
            PseudonymGenerationMethod = method,
            PseudonymLength = length,
            PseudonymPrefix = "t_",
            PseudonymSuffix = "",
        };

    [Theory]
    [InlineData(PseudonymGenerationMethod.FullRandomBase32Encoded, 9u, 35_184_372_088_832d)]
    [InlineData(PseudonymGenerationMethod.FullRandomBase32Encoded, 1u, 32d)]
    [InlineData(PseudonymGenerationMethod.FullRandomBase62Encoded, 2u, 3_844d)]
    [InlineData(PseudonymGenerationMethod.FullRandomHexEncoded, 3u, 4_096d)]
    [InlineData(PseudonymGenerationMethod.SecureRandomBase64UrlEncoded, 2u, 65_536d)]
    public void DistinctValues_ForARandomMethod_ShouldBeTheAlphabetToTheLength(
        PseudonymGenerationMethod method,
        uint length,
        double expected
    )
    {
        PseudonymCapacity.DistinctValues(method, length).Should().Be(expected);
    }

    [Theory]
    [InlineData(PseudonymGenerationMethod.External)]
    [InlineData(PseudonymGenerationMethod.Voprf)]
    public void DistinctValues_ForAMethodThatDoesNotDrawAtRandom_ShouldBeNull(
        PseudonymGenerationMethod method
    )
    {
        PseudonymCapacity.DistinctValues(method, 32).Should().BeNull();
    }

    [Fact]
    public void IsFillingUp_ForTheReportedDeployment_ShouldBeFalse()
    {
        // 50 million 9-character Base32 pseudonyms: 0.00014% of the space.
        PseudonymCapacity
            .IsFillingUp(
                Namespace(PseudonymGenerationMethod.FullRandomBase32Encoded, 9),
                50_000_000
            )
            .Should()
            .BeFalse();
    }

    [Theory]
    [InlineData(255, false)]
    [InlineData(256, true)]
    public void IsFillingUp_ShouldStartAtAQuarter(long count, bool expected)
    {
        // 32² = 1,024 possible pseudonyms; a quarter of them is 256.
        PseudonymCapacity
            .IsFillingUp(Namespace(PseudonymGenerationMethod.FullRandomBase32Encoded, 2), count)
            .Should()
            .Be(expected);
    }

    [Fact]
    public void IsFillingUp_ForAnExternalNamespace_ShouldBeFalse()
    {
        PseudonymCapacity
            .IsFillingUp(Namespace(PseudonymGenerationMethod.External, 1), long.MaxValue)
            .Should()
            .BeFalse();
    }

    [Theory]
    [InlineData(PseudonymGenerationMethod.FullRandomBase32Encoded, 5u, true)] // 3.4 × 10⁷
    [InlineData(PseudonymGenerationMethod.FullRandomBase32Encoded, 6u, false)] // 1.1 × 10⁹
    [InlineData(PseudonymGenerationMethod.FullRandomHexEncoded, 6u, true)]
    [InlineData(PseudonymGenerationMethod.Uuid4, 36u, false)]
    [InlineData(PseudonymGenerationMethod.External, 1u, false)]
    public void IsShort_ShouldFlagLengthsWithLittleHeadroom(
        PseudonymGenerationMethod method,
        uint length,
        bool expected
    )
    {
        PseudonymCapacity.IsShort(method, length).Should().Be(expected);
    }

    [Fact]
    public void IsShort_ForAnAbsurdLength_ShouldNotOverflowIntoAWarning()
    {
        PseudonymCapacity
            .IsShort(PseudonymGenerationMethod.FullRandomBase62Encoded, 10_000)
            .Should()
            .BeFalse();
    }

    [Theory]
    [InlineData(32d, "32")]
    [InlineData(33_554_432d, "33,554,432")]
    [InlineData(35_184_372_088_832d, "3.5 × 10¹³")]
    [InlineData(9.96e13, "1 × 10¹⁴")]
    [InlineData(double.PositiveInfinity, "∞")]
    public void Format_ShouldGroupSmallCountsAndAbbreviateLargeOnes(double count, string expected)
    {
        PseudonymCapacity.Format(count, CultureInfo.InvariantCulture).Should().Be(expected);
    }

    [Fact]
    public void Format_ShouldUseTheCulturesSeparators()
    {
        PseudonymCapacity
            .Format(35_184_372_088_832d, CultureInfo.GetCultureInfo("de-DE"))
            .Should()
            .Be("3,5 × 10¹³");
    }
}
