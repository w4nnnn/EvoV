using System.Windows.Forms;

namespace EvoV.UI
{
    /// <summary>
    /// Shared WinForms key-to-ASCII mapper used by in-game text inputs (EvoV Mobile SMS/call
    /// chat and NPC free-text chat).
    /// </summary>
    public static class KeyboardInputMapper
    {
        public static char MapKeyToAscii(Keys key, bool shift)
        {
            if (key >= Keys.A && key <= Keys.Z)
            {
                char c = (char)('a' + (key - Keys.A));
                return shift ? char.ToUpperInvariant(c) : c;
            }

            if (key >= Keys.D0 && key <= Keys.D9)
            {
                int digit = key - Keys.D0;
                if (!shift)
                {
                    return (char)('0' + digit);
                }

                switch (digit)
                {
                    case 1: return '!';
                    case 4: return '$';
                    case 5: return '%';
                    case 7: return '&';
                    case 9: return '(';
                    case 0: return ')';
                    default: return '\0';
                }
            }

            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }

            switch (key)
            {
                case Keys.Space: return ' ';
                case Keys.Oemcomma: return ',';
                case Keys.OemPeriod: return '.';
                case Keys.OemQuestion: return shift ? '?' : '/';
                case Keys.OemMinus: return shift ? '_' : '-';
                case Keys.Oemplus: return shift ? '+' : '=';
                case Keys.OemQuotes: return shift ? '"' : '\'';
                case Keys.OemSemicolon: return shift ? ':' : ';';
                default: return '\0';
            }
        }
    }
}
