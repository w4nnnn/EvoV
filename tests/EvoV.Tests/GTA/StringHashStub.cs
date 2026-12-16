using System.Text;

namespace GTA
{
    /// <summary>
    /// Minimal stand-in for SHVDN's <c>GTA.StringHash</c> so pure-C# code using stat name
    /// hashes compiles in the test project. Jenkins one-at-a-time, mirroring SHVDN exactly.
    /// </summary>
    public static class StringHash
    {
        public static uint AtStringHash(string input, uint initValue = 0)
        {
            if (input == null)
            {
                return initValue;
            }
            uint hash = initValue;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 'A' && c <= 'Z')
                {
                    c = (char)(c + 32);
                }
                hash += c;
                hash += hash << 10;
                hash ^= hash >> 6;
            }
            hash += hash << 3;
            hash ^= hash >> 11;
            hash += hash << 15;
            return hash;
        }

        public static uint AtStringHashUtf8(string input, uint initValue = 0)
        {
            if (input == null)
            {
                return initValue;
            }
            return AtStringHash(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(input)), initValue);
        }
    }
}
