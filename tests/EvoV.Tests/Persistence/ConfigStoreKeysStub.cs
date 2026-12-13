namespace EvoV.Persistence
{
    /// <summary>
    /// Test-compile implementation of the ConfigStore keys-validation hook: without the
    /// WinForms assembly the Keys enum cannot be checked, so non-empty values are accepted.
    /// The game build implements the real Enum.TryParse&lt;Keys&gt; check.
    /// </summary>
    public sealed partial class ConfigStore
    {
        private static partial bool IsValidKeysValue(string rawKey)
        {
            return !string.IsNullOrEmpty(rawKey);
        }
    }
}
