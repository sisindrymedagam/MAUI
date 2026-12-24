using System.Text;

namespace Passkeeper.Security;

public sealed record CsvImportResult(List<BackupPassword> Passwords, List<BackupCode> Codes, int RowsSkipped);

/// <summary>Imports Chrome/Edge/Brave password CSVs and Bitwarden CSV exports (including login_totp).</summary>
public static class CsvImporter
{
    public static CsvImportResult Parse(string csv, DateTime? nowUtc = null)
    {
        DateTime now = nowUtc ?? DateTime.UtcNow;
        List<List<string>> rows = ReadRows(csv.TrimStart('﻿'));
        List<BackupPassword> passwords = [];
        List<BackupCode> codes = [];
        int skipped = 0;
        if (rows.Count == 0)
            return new CsvImportResult(passwords, codes, 0);

        Dictionary<string, int> header = rows[0]
            .Select((name, index) => (name: name.Trim().ToLowerInvariant(), index))
            .Where(h => h.name.Length > 0)
            .GroupBy(h => h.name)
            .ToDictionary(g => g.Key, g => g.First().index);

        int Col(params string[] names) => names.Select(n => header.TryGetValue(n, out int i) ? i : -1).FirstOrDefault(i => i >= 0, -1);
        int cName = Col("name", "title"), cUrl = Col("url", "login_uri", "website"), cUser = Col("username", "login_username", "user"),
            cPass = Col("password", "login_password"), cNote = Col("note", "notes"), cTotp = Col("login_totp", "totp");

        if (cUrl < 0 && cName < 0 || cUser < 0 || cPass < 0 && cTotp < 0)
            throw new BackupException("Unrecognised CSV format. Expected a Chrome or Bitwarden password export.");

        string Get(List<string> row, int col) => col >= 0 && col < row.Count ? row[col].Trim() : "";

        foreach (List<string> row in rows.Skip(1))
        {
            if (row.All(string.IsNullOrWhiteSpace))
                continue;

            string name = Get(row, cName), url = Get(row, cUrl), user = Get(row, cUser), pass = row.Count > cPass && cPass >= 0 ? row[cPass] : "";
            string site = url.Length > 0 ? url : name;
            bool added = false;

            if (pass.Length > 0 && site.Length > 0 && user.Length > 0)
            {
                string note = Get(row, cNote);
                passwords.Add(new BackupPassword(site, user, pass, note.Length > 0 ? note : null, name.Length > 0 ? name : null, now, now));
                added = true;
            }

            string totp = Get(row, cTotp);
            if (totp.Length > 0)
            {
                string account = user.Length > 0 ? user : name;
                string issuer = name;
                TotpParameters? p = null;
                if (Totp.TryParseUri(totp, out string uriAccount, out string uriIssuer, out TotpParameters parsed))
                {
                    p = parsed;
                    if (uriAccount.Length > 0) account = uriAccount;
                    if (uriIssuer.Length > 0) issuer = uriIssuer;
                }
                else if (Totp.IsValidSecret(totp))
                {
                    p = new TotpParameters(Totp.NormalizeSecret(totp));
                }

                if (p is not null)
                {
                    codes.Add(new BackupCode(account, issuer, p.Secret, p.Algorithm, p.Digits, p.Period, now, now));
                    added = true;
                }
            }

            if (!added)
                skipped++;
        }
        return new CsvImportResult(passwords, codes, skipped);
    }

    /// <summary>RFC 4180 reader: quoted fields, escaped quotes (""), embedded commas and newlines.</summary>
    internal static List<List<string>> ReadRows(string text)
    {
        List<List<string>> rows = [];
        List<string> row = [];
        StringBuilder field = new();
        bool quoted = false, any = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') { quoted = true; any = true; }
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); any = true; }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                if (any || field.Length > 0) { row.Add(field.ToString()); rows.Add(row); }
                row = []; field.Clear(); any = false;
            }
            else { field.Append(c); any = true; }
        }
        if (any || field.Length > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}
