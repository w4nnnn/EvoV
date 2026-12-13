using System;
using System.Windows.Forms;

namespace EvoV.Persistence
{
    /// <summary>
    /// Game-build implementation of the ConfigStore keys-validation hook: accepts any value
    /// that parses as a System.Windows.Forms.Keys member other than None.
    /// </summary>
    public sealed partial class ConfigStore
    {
        private static partial bool IsValidKeysValue(string rawKey)
        {
            return Enum.TryParse(rawKey, ignoreCase: true, out Keys parsed) && parsed != Keys.None;
        }
    }
}
