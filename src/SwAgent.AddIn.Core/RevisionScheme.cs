using System.Linq;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The revision after a revision table's last one (plan 12.F, deviation 2): a number plus one, keeping its width (09, 10);
/// capital letters counted as columns are (A, B … Z, AA, AB); A for a table with none. Anything else has no next, and
/// table.add_revision then needs one given.
/// </summary>
public static class RevisionScheme
{
    public static string? Next(string? last)
    {
        if (string.IsNullOrWhiteSpace(last)) return "A";
        string s = last!.Trim();
        if (s.All(c => c >= '0' && c <= '9'))
        {
            var digits = s.ToCharArray();
            int i = digits.Length - 1;
            while (i >= 0 && digits[i] == '9')
            {
                digits[i] = '0';
                i--;
            }
            if (i < 0) return "1" + new string(digits);
            digits[i]++;
            return new string(digits);
        }
        if (s.All(c => c >= 'A' && c <= 'Z'))
        {
            var letters = s.ToCharArray();
            int i = letters.Length - 1;
            while (i >= 0 && letters[i] == 'Z')
            {
                letters[i] = 'A';
                i--;
            }
            if (i < 0) return "A" + new string(letters);
            letters[i]++;
            return new string(letters);
        }
        return null;
    }
}
