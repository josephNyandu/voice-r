namespace CtrlPModal;

/// <summary>
/// Clé API Mistral : priorité au champ saisi dans Réglages, sinon variable d'environnement <c>MISTRAL_API_KEY</c>.
/// </summary>
internal static class TranscriptionConfig
{
    private static string? _override;

    /// <summary>Non persisté : valeur de session uniquement.</summary>
    public static string? ApiKeyOverride
    {
        get => _override;
        set => _override = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public static string? EffectiveApiKey =>
        !string.IsNullOrWhiteSpace(_override)
            ? _override
            : Environment.GetEnvironmentVariable("MISTRAL_API_KEY");
}
