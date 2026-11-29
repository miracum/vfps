using Vfps.Voprf.Server.Config;

namespace Vfps.Voprf.Server.Security;

/// <summary>
/// Decides whether a configuration is one this server is willing to start with.
/// </summary>
/// <remarks>
/// <para>
/// The protections in <see cref="HardeningConfig"/> can be turned off, because developing
/// against a service that demands TLS and a client certificate is miserable. The risk is that
/// the configuration which made that pleasant follows the service into production, where
/// nothing about a working deployment would reveal that it is answering anyone who asks.
/// </para>
/// <para>
/// So the relaxed configuration is refused outright anywhere but Development. Getting it into
/// production takes deliberately setting the environment as well, which is no longer something
/// that happens by forgetting.
/// </para>
/// <para>
/// A pure function rather than logic inlined into startup so it can be unit-tested against
/// every combination without standing up a host.
/// </para>
/// </remarks>
internal static class HardeningGuard
{
    /// <summary>
    /// Returns the reasons this configuration is unacceptable; empty means it may start.
    /// </summary>
    public static IReadOnlyList<string> Validate(VoprfServerConfig config, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(config);

        var errors = new List<string>();

        if (!config.Hardening.IsEnabled && !isDevelopment)
        {
            errors.Add(
                $"{VoprfServerConfig.SectionName}:Hardening:IsEnabled is false outside the "
                    + "Development environment. That configuration serves the key over plaintext to "
                    + "unauthenticated callers. Set it to true, or set ASPNETCORE_ENVIRONMENT to "
                    + "Development if this really is a development machine."
            );
        }

        ValidateKey(config.Key, config.Hardening.IsEnabled, errors);

        if (
            config.Hardening.IsEnabled
            && config.Hardening.RequireAuthentication
            && config.Authentication.Mode == AuthenticationMode.Jwt
            && string.IsNullOrWhiteSpace(config.Authentication.Jwt.Authority)
        )
        {
            errors.Add(
                $"{VoprfServerConfig.SectionName}:Authentication:Mode is Jwt but "
                    + "Authentication:Jwt:Authority is empty."
            );
        }

        // Anyone who can call BlindEvaluate can compute the pseudonym of any value they can guess
        // - and the identifiers this pseudonymizes are rarely hard to guess - so who may call is
        // the whole security boundary. Both checks below close a way for that boundary to end up
        // being "anyone the issuer or some public CA ever vouched for" without anybody choosing it.
        if (
            config.Hardening.IsEnabled
            && config.Hardening.RequireAuthentication
            && config.Authentication.Mode == AuthenticationMode.Jwt
            && string.IsNullOrWhiteSpace(config.Authentication.Jwt.Audience)
        )
        {
            errors.Add(
                $"{VoprfServerConfig.SectionName}:Authentication:Mode is Jwt but "
                    + "Authentication:Jwt:Audience is empty. Without an audience every token the "
                    + "issuer hands out, including ones minted for unrelated applications, would be "
                    + "accepted. Set it to the audience the issuer puts in tokens meant for this "
                    + "service."
            );
        }

        if (
            config.Hardening.IsEnabled
            && config.Hardening.RequireAuthentication
            && config.Authentication.Mode == AuthenticationMode.ClientCertificate
            && string.IsNullOrWhiteSpace(
                config.Authentication.ClientCertificate.TrustedCaCertificatesPath
            )
            && config.Authentication.ClientCertificate.AllowedThumbprints.Count == 0
        )
        {
            errors.Add(
                $"{VoprfServerConfig.SectionName}:Authentication:Mode is ClientCertificate but "
                    + "neither Authentication:ClientCertificate:TrustedCaCertificatesPath nor "
                    + "Authentication:ClientCertificate:AllowedThumbprints is set. Client "
                    + "certificates would then be checked against the operating system's public "
                    + "roots, and any client certificate a public CA issues would be accepted. Point "
                    + "TrustedCaCertificatesPath at the CA that issues this service's client "
                    + "certificates."
            );
        }

        // A client certificate is presented during the TLS handshake, so there is no way to send
        // one over a plaintext connection. Left alone this starts, reports a healthy posture,
        // passes its probes - and refuses every call with 403, which reads exactly like an
        // ordinary authentication failure and sends whoever is debugging it into the client's
        // certificates instead of here.
        if (
            config.Hardening.IsEnabled
            && config.Hardening.RequireAuthentication
            && config.Authentication.Mode == AuthenticationMode.ClientCertificate
            && !config.Hardening.RequireTls
        )
        {
            errors.Add(
                $"{VoprfServerConfig.SectionName}:Authentication:Mode is ClientCertificate with "
                    + "Hardening:RequireTls false. A client certificate is presented during the TLS "
                    + "handshake, so on a plaintext connection no caller could ever authenticate and "
                    + "every request would be refused. Turn RequireTls back on, or use "
                    + "Authentication:Mode Jwt, which a mesh terminating TLS in front of this "
                    + "process can carry."
            );
        }

        if (config.MaxBatchSize <= 0)
        {
            errors.Add($"{VoprfServerConfig.SectionName}:MaxBatchSize must be greater than zero.");
        }

        if (config.Hardening.MaxReceiveMessageSizeBytes <= 0)
        {
            errors.Add(
                $"{VoprfServerConfig.SectionName}:Hardening:MaxReceiveMessageSizeBytes must be "
                    + "greater than zero."
            );
        }

        if (config.Hardening.RateLimit.IsEnabled)
        {
            if (config.Hardening.RateLimit.PermitsPerWindow <= 0)
            {
                errors.Add(
                    $"{VoprfServerConfig.SectionName}:Hardening:RateLimit:PermitsPerWindow must be "
                        + "greater than zero while the limiter is enabled."
                );
            }

            if (config.Hardening.RateLimit.Window <= TimeSpan.Zero)
            {
                errors.Add(
                    $"{VoprfServerConfig.SectionName}:Hardening:RateLimit:Window must be greater "
                        + "than zero while the limiter is enabled."
                );
            }
        }

        return errors;
    }

    private static void ValidateKey(KeyConfig key, bool hardened, List<string> errors)
    {
        const string prefix = $"{VoprfServerConfig.SectionName}:Key";

        if (hardened && key.Source == KeySource.Ephemeral)
        {
            errors.Add(
                $"{prefix}:Source is Ephemeral with hardening enabled. An ephemeral key is "
                    + "regenerated on every restart, which silently invalidates every pseudonym "
                    + "already issued. Configure File, Base64, or Seed."
            );
        }

        switch (key.Source)
        {
            case KeySource.File when string.IsNullOrWhiteSpace(key.FilePath):
                errors.Add($"{prefix}:Source is File but {prefix}:FilePath is empty.");
                break;

            case KeySource.Base64 when string.IsNullOrWhiteSpace(key.Base64):
                errors.Add($"{prefix}:Source is Base64 but {prefix}:Base64 is empty.");
                break;

            case KeySource.Seed
                when string.IsNullOrWhiteSpace(key.FilePath)
                    && string.IsNullOrWhiteSpace(key.Base64):
                errors.Add(
                    $"{prefix}:Source is Seed but neither {prefix}:FilePath nor {prefix}:Base64 "
                        + "holds the seed."
                );
                break;

            default:
                break;
        }

        if (string.IsNullOrWhiteSpace(key.KeyId))
        {
            errors.Add(
                $"{prefix}:KeyId is empty. It is returned with every answer so a store of "
                    + "pseudonyms can record which key produced them."
            );
        }
        else if (key.KeyId.Contains('.', StringComparison.Ordinal))
        {
            // Clients may carry the key id in the pseudonym itself as "<keyId>.<pseudonym>", so
            // that every stored value says which generation produced it. A dot inside the id
            // would make those two halves impossible to tell apart - and the symptom would be a
            // store that cannot be migrated, discovered only at the rotation it was meant to
            // enable.
            errors.Add(
                $"{prefix}:KeyId '{key.KeyId}' contains '.', which clients use to separate the "
                    + "key id from the pseudonym. Use an id without one."
            );
        }
    }
}
