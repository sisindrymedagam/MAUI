using Passkeeper.Security;
using Xunit;

namespace Passkeeper.Tests;

public class TotpTests
{
    // RFC 6238 Appendix B test vectors (8 digits, T = 59s).
    private static readonly DateTime T59 = DateTime.UnixEpoch.AddSeconds(59);

    [Theory]
    [InlineData("SHA1", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", "94287082")]
    [InlineData("SHA256", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZA", "46119246")]
    [InlineData("SHA512", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNA", "90693936")]
    public void Rfc6238Vectors(string algorithm, string secret, string expected) =>
        Assert.Equal(expected, Totp.Generate(new TotpParameters(secret, algorithm, 8, 30), T59));

    [Fact]
    public void SixDigitCodeIsTruncatedVector() =>
        Assert.Equal("287082", Totp.Generate(new TotpParameters("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"), T59));

    [Fact]
    public void SecretIsNormalised() =>
        Assert.Equal("287082", Totp.Generate(new TotpParameters("gezd gnbv-gy3t qojq gezd gnbv gy3t qojq"), T59));

    [Theory]
    [InlineData(0, 30)]
    [InlineData(29, 1)]
    [InlineData(30, 30)]
    [InlineData(59, 1)]
    public void SecondsRemaining(int unix, int expected) =>
        Assert.Equal(expected, Totp.SecondsRemaining(30, DateTime.UnixEpoch.AddSeconds(unix)));

    [Theory]
    [InlineData("JBSWY3DPEHPK3PXP", true)]
    [InlineData("jbsw y3dp ehpk 3pxp", true)]
    [InlineData("", false)]
    [InlineData("SHORT", false)]
    [InlineData("NOT-BASE32-1890!!!!", false)]
    public void SecretValidation(string secret, bool valid) => Assert.Equal(valid, Totp.IsValidSecret(secret));

    [Fact]
    public void ParsesOtpauthUri()
    {
        bool ok = Totp.TryParseUri("otpauth://totp/GitHub:me%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=GitHub&digits=8&period=60&algorithm=SHA256",
            out string account, out string issuer, out TotpParameters p);
        Assert.True(ok);
        Assert.Equal("me@example.com", account);
        Assert.Equal("GitHub", issuer);
        Assert.Equal(new TotpParameters("JBSWY3DPEHPK3PXP", "SHA256", 8, 60), p);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("otpauth://hotp/x?secret=JBSWY3DPEHPK3PXP")]
    [InlineData("otpauth://totp/x")]
    public void RejectsBadUris(string uri) => Assert.False(Totp.TryParseUri(uri, out _, out _, out _));
}

public class PinPolicyTests
{
    [Theory]
    [InlineData("482915", true)]
    [InlineData("48291", false)]
    [InlineData("4829150", false)]
    [InlineData("48a915", false)]
    public void Format(string pin, bool valid) => Assert.Equal(valid, PinPolicy.IsValidFormat(pin));

    [Theory]
    [InlineData("000000", true)]
    [InlineData("123456", true)]
    [InlineData("654321", true)]
    [InlineData("121212", true)]
    [InlineData("482915", false)]
    public void Weak(string pin, bool weak) => Assert.Equal(weak, PinPolicy.IsTooWeak(pin));

    [Fact]
    public void HashVerifiesAndIsSalted()
    {
        string a = PinPolicy.Hash("482915");
        string b = PinPolicy.Hash("482915");
        Assert.NotEqual(a, b);
        Assert.True(PinPolicy.Verify("482915", a));
        Assert.False(PinPolicy.Verify("482916", a));
        Assert.False(PinPolicy.Verify("482915", null));
        Assert.False(PinPolicy.Verify("482915", "garbage"));
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 30)]
    [InlineData(6, 60)]
    [InlineData(7, 300)]
    [InlineData(8, 900)]
    [InlineData(9, 3600)]
    [InlineData(100, 3600)]
    public void Lockout(int failures, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), PinPolicy.LockoutFor(failures));
}

public class BackupCryptoTests
{
    private static BackupData Sample() => new(1, DateTime.UtcNow,
        [new BackupPassword("https://a.example", "me", "p@ss", "note", "A", DateTime.UtcNow, DateTime.UtcNow)],
        [new BackupCode("me", "A", "JBSWY3DPEHPK3PXP", "SHA1", 6, 30, DateTime.UtcNow, DateTime.UtcNow)]);

    [Fact]
    public void RoundTrips()
    {
        BackupData original = Sample();
        byte[] file = BackupCrypto.Encrypt(original, "correct horse battery");
        BackupData restored = BackupCrypto.Decrypt(file, "correct horse battery");
        Assert.Equal(original.Passwords, restored.Passwords);
        Assert.Equal(original.Codes, restored.Codes);
    }

    [Fact]
    public void FileDoesNotContainPlaintext()
    {
        byte[] file = BackupCrypto.Encrypt(Sample(), "correct horse battery");
        string text = System.Text.Encoding.UTF8.GetString(file);
        Assert.DoesNotContain("p@ss", text);
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", text);
    }

    [Fact]
    public void WrongPasswordFails() =>
        Assert.Throws<BackupException>(() => BackupCrypto.Decrypt(BackupCrypto.Encrypt(Sample(), "correct horse battery"), "wrong password!!"));

    [Fact]
    public void TamperingFails()
    {
        byte[] file = BackupCrypto.Encrypt(Sample(), "correct horse battery");
        file[^20] ^= 0x01;
        Assert.Throws<BackupException>(() => BackupCrypto.Decrypt(file, "correct horse battery"));
        byte[] header = BackupCrypto.Encrypt(Sample(), "correct horse battery");
        header[7] ^= 0x01; // salt byte: changes key and associated data
        Assert.Throws<BackupException>(() => BackupCrypto.Decrypt(header, "correct horse battery"));
    }

    [Fact]
    public void RejectsShortPasswordAndForeignFiles()
    {
        Assert.Throws<BackupException>(() => BackupCrypto.Encrypt(Sample(), "short"));
        Assert.Throws<BackupException>(() => BackupCrypto.Decrypt(new byte[100], "whatever password"));
    }
}

public class PasswordGeneratorTests
{
    [Fact]
    public void HonoursLengthAndClasses()
    {
        for (int i = 0; i < 200; i++)
        {
            string pw = PasswordGenerator.Generate(12, true, true, true, true)!;
            Assert.Equal(12, pw.Length);
            Assert.Contains(pw, char.IsAsciiLetterLower);
            Assert.Contains(pw, char.IsAsciiLetterUpper);
            Assert.Contains(pw, char.IsAsciiDigit);
            Assert.Contains(pw, c => PasswordGenerator.Special.Contains(c));
        }
    }

    [Fact]
    public void OnlySelectedClassesAreUsed()
    {
        string pw = PasswordGenerator.Generate(64, false, false, true, false)!;
        Assert.All(pw, c => Assert.True(char.IsAsciiDigit(c)));
    }

    [Fact]
    public void NothingSelectedOrTooShortReturnsNull()
    {
        Assert.Null(PasswordGenerator.Generate(12, false, false, false, false));
        Assert.Null(PasswordGenerator.Generate(3, true, true, true, true));
    }

    [Fact]
    public void OutputsDiffer() =>
        Assert.NotEqual(PasswordGenerator.Generate(24, true, true, true, true), PasswordGenerator.Generate(24, true, true, true, true));
}

public class CsvImporterTests
{
    [Fact]
    public void ParsesChromeExport()
    {
        string csv = "name,url,username,password,note\r\nExample,https://example.com/login,me@x.com,\"p,\"\"w\"\"d\",\"line1\nline2\"\r\nNoPass,https://b.com,u,,\r\n";
        CsvImportResult r = CsvImporter.Parse(csv);
        Assert.Single(r.Passwords);
        Assert.Equal("p,\"w\"d", r.Passwords[0].Password);
        Assert.Equal("line1\nline2", r.Passwords[0].Note);
        Assert.Equal("https://example.com/login", r.Passwords[0].Url);
        Assert.Equal(1, r.RowsSkipped);
    }

    [Fact]
    public void ParsesBitwardenWithTotp()
    {
        string csv = "folder,favorite,type,name,notes,fields,reprompt,login_uri,login_username,login_password,login_totp\n" +
                     ",,login,GitHub,,,0,https://github.com,octo,hunter2,otpauth://totp/GitHub:octo?secret=JBSWY3DPEHPK3PXP&issuer=GitHub\n" +
                     ",,login,Bare,,,0,https://bare.example,bob,pw,jbsw y3dp ehpk 3pxp\n" +
                     ",,login,TotpOnly,,,0,,alice,,JBSWY3DPEHPK3PXP\n";
        CsvImportResult r = CsvImporter.Parse(csv);
        Assert.Equal(2, r.Passwords.Count);
        Assert.Equal(3, r.Codes.Count);
        Assert.Equal("GitHub", r.Codes[0].Issuer);
        Assert.Equal("JBSWY3DPEHPK3PXP", r.Codes[1].Secret);
    }

    [Fact]
    public void RejectsUnknownFormat() =>
        Assert.Throws<BackupException>(() => CsvImporter.Parse("a,b,c\n1,2,3\n"));
}

public class CredentialMatcherTests
{
    [Theory]
    [InlineData("https://example.com/login", "example.com", "com.x", true)]
    [InlineData("example.com", "example.com", "com.x", true)]
    [InlineData("https://example.com", "login.example.com", "com.x", true)]
    [InlineData("https://example.com", "evilexample.com", "com.x", false)]
    [InlineData("https://example.com", "example.com.evil.io", "com.x", false)]
    [InlineData("https://login.example.com", "example.com", "com.x", false)]
    [InlineData("https://example.com", "", "com.x", false)]
    [InlineData("androidapp://com.bank.app", "", "com.bank.app", true)]
    [InlineData("androidapp://com.bank.app", "", "com.evil.app", false)]
    [InlineData("", "example.com", "com.x", false)]
    public void Matches(string saved, string domain, string package, bool expected) =>
        Assert.Equal(expected, Passkeeper.Platforms.Android.Autofill.CredentialMatcher.Matches(saved, domain, package));
}
