namespace FabricaWebRender.Services;

public static class GerenciadorWriteAuthorization
{
    public static bool IsAllowed(IConfiguration configuration, string email)
    {
        if (!configuration.GetValue<bool>("Gerenciador:WritesEnabled"))
        {
            return false;
        }

        string? configuredEmails = configuration["Gerenciador:WritesAllowedEmails"];
        if (string.IsNullOrWhiteSpace(configuredEmails))
        {
            configuredEmails = configuration["Gerenciador:WritesAllowedEmail"];
        }

        return !string.IsNullOrWhiteSpace(configuredEmails) &&
            configuredEmails
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(authorizedEmail =>
                    string.Equals(email, authorizedEmail, StringComparison.OrdinalIgnoreCase));
    }
}
