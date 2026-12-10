using System.Globalization;
using Vfps.Protos;

namespace Vfps.PseudonymGenerators;

/// <summary>
/// How many distinct pseudonyms a generation method and length can produce, and how close a
/// namespace is to running out of them.
/// </summary>
/// <remarks>
/// A pseudonym is unique in its namespace, so a random draw that hits one already stored is
/// thrown away and drawn again. The fill ratio - stored pseudonyms over possible ones - is the
/// chance of that happening on each draw, and also the chance that a string of the right shape,
/// guessed at random, is a valid pseudonym. Neither matters at all at the sizes a sensible length
/// gives (50 million 9-character Base32 pseudonyms fill 0.00014% of their space); both start to
/// at the sizes a deliberately short one does.
/// </remarks>
public static class PseudonymCapacity
{
    /// <summary>
    /// The fill ratio past which a namespace is reported as filling up. At 25%, one in four
    /// generated pseudonyms has to be drawn again and one in four random guesses is a valid
    /// pseudonym - still well before generating gets anywhere near failing (that takes ten taken
    /// draws in a row: about one in a million here, one in a thousand at 50%), so there is time
    /// to move to a namespace with longer
    /// pseudonyms.
    /// </summary>
    public const double WarningFillRatio = 0.25;

    /// <summary>
    /// Below this many pseudonyms of headroom - <see cref="DistinctValues"/> times
    /// <see cref="WarningFillRatio"/> - a length is called out as short when a namespace is
    /// created. Ten million: a single large study's worth of identifiers.
    /// </summary>
    public const double ShortLengthHeadroom = 10_000_000;

    /// <summary>
    /// The number of distinct pseudonyms <paramref name="method"/> can produce at
    /// <paramref name="length"/>, excluding any prefix or suffix (which are the same for every
    /// pseudonym of a namespace). Null for a method whose pseudonyms vfps doesn't draw at random:
    /// an external one's come from elsewhere, and a value-dependent one's are derived from at
    /// least 128 bits of output.
    /// </summary>
    /// <remarks>
    /// A double rather than an integer type: the counts run to 2^256 and beyond, far past any
    /// integer type, and only their order of magnitude ever matters. Overflows to infinity for an
    /// absurd length, which every comparison here handles.
    /// </remarks>
    public static double? DistinctValues(PseudonymGenerationMethod method, uint length) =>
        method switch
        {
            PseudonymGenerationMethod.FullRandomBase32Encoded => Math.Pow(32, length),
            PseudonymGenerationMethod.FullRandomBase62Encoded => Math.Pow(62, length),
            PseudonymGenerationMethod.FullRandomHexEncoded => Math.Pow(16, length),
            // The length is the number of random bytes, Base64url-encoded behind a host and time
            // marker that don't vary enough to count.
            PseudonymGenerationMethod.Unspecified
            or PseudonymGenerationMethod.SecureRandomBase64UrlEncoded => Math.Pow(256, length),
            PseudonymGenerationMethod.Uuid4 => Math.Pow(2, 122),
            // 74 random bits within each millisecond; the timestamp only adds to that.
            PseudonymGenerationMethod.Uuid7 => Math.Pow(2, 74),
            _ => null,
        };

    /// <summary>
    /// The share of <paramref name="namespace"/>'s possible pseudonyms that
    /// <paramref name="pseudonymCount"/> stored pseudonyms take up, or null where
    /// <see cref="DistinctValues"/> is.
    /// </summary>
    public static double? FillRatio(Data.Models.Namespace @namespace, long pseudonymCount) =>
        DistinctValues(@namespace.PseudonymGenerationMethod, @namespace.PseudonymLength) is { } max
            ? pseudonymCount / max
            : null;

    /// <summary>Whether a namespace holding <paramref name="pseudonymCount"/> pseudonyms is filling up.</summary>
    public static bool IsFillingUp(Data.Models.Namespace @namespace, long pseudonymCount) =>
        FillRatio(@namespace, pseudonymCount) >= WarningFillRatio;

    /// <summary>
    /// Whether <paramref name="method"/> at <paramref name="length"/> leaves less headroom than
    /// <see cref="ShortLengthHeadroom"/> - worth pointing out before a namespace is created with
    /// it, while the length can still be changed.
    /// </summary>
    public static bool IsShort(PseudonymGenerationMethod method, uint length) =>
        DistinctValues(method, length) * WarningFillRatio < ShortLengthHeadroom;

    /// <summary>
    /// A count for display: digits grouped as usual up to a billion, and in scientific notation
    /// beyond, where every digit past the first two is noise - "35,184,372,088,832" says less than
    /// "3.5 × 10¹³".
    /// </summary>
    public static string Format(double count, IFormatProvider? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;

        if (double.IsPositiveInfinity(count))
        {
            return "∞";
        }

        if (count < 1e9)
        {
            return Math.Round(count).ToString("N0", culture);
        }

        var exponent = (int)Math.Floor(Math.Log10(count));
        var mantissa = count / Math.Pow(10, exponent);

        // Rounding can carry the mantissa to 10.0 (9.96 × 10¹³ is 1.0 × 10¹⁴).
        if (Math.Round(mantissa, 1) >= 10)
        {
            mantissa /= 10;
            exponent++;
        }

        return $"{mantissa.ToString("0.#", culture)} × 10{Superscript(exponent)}";
    }

    private static string Superscript(int value) =>
        string.Concat(
            value
                .ToString(CultureInfo.InvariantCulture)
                .Select(static c =>
                    c switch
                    {
                        '0' => '⁰',
                        '1' => '¹',
                        '2' => '²',
                        '3' => '³',
                        '4' => '⁴',
                        '5' => '⁵',
                        '6' => '⁶',
                        '7' => '⁷',
                        '8' => '⁸',
                        _ => '⁹',
                    }
                )
        );
}
