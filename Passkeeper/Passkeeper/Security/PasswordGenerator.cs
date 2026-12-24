using System.Security.Cryptography;

namespace Passkeeper.Security;

/// <summary>Cryptographically secure password generator; guarantees at least one character from every selected class.</summary>
public static class PasswordGenerator
{
    public const string Lowercase = "abcdefghijklmnopqrstuvwxyz";
    public const string Uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    public const string Digits = "0123456789";
    public const string Special = "!@#$%^&*()_+-=[]{}|;:,.<>?";

    public static string? Generate(int length, bool lower, bool upper, bool digits, bool special)
    {
        List<string> sets = [];
        if (lower) sets.Add(Lowercase);
        if (upper) sets.Add(Uppercase);
        if (digits) sets.Add(Digits);
        if (special) sets.Add(Special);
        if (sets.Count == 0 || length < sets.Count)
            return null;

        string all = string.Concat(sets);
        char[] result = new char[length];
        for (int i = 0; i < length; i++)
        {
            // First one slot per selected class, remaining slots from the union.
            string source = i < sets.Count ? sets[i] : all;
            result[i] = source[RandomNumberGenerator.GetInt32(source.Length)];
        }

        // Fisher-Yates so the guaranteed characters aren't always at the front.
        for (int i = length - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (result[i], result[j]) = (result[j], result[i]);
        }
        return new string(result);
    }
}
