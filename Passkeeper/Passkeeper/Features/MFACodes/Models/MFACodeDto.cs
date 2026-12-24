using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using Passkeeper.Security;

namespace Passkeeper.Features.MFACodes.Models;

[Table("MFACodes")]
public class MFACodeDto : INotifyPropertyChanged
{
    private string _code = "------";
    private int _timeRemaining;

    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    //Username / label
    [Required]
    public string AccountName { get; set; } = "";

    //Base32 shared secret
    [Required]
    public string AccountSecret { get; set; } = "";

    //Code issuer
    public string Issuer { get; set; } = "";

    public string Algorithm { get; set; } = "SHA1";

    public int Digits { get; set; } = 6;

    public int Period { get; set; } = 30;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    [Ignore]
    public string DisplayName => string.IsNullOrWhiteSpace(AccountName) ? Issuer : AccountName;

    [Ignore]
    public string Name => string.IsNullOrWhiteSpace(Issuer) ? DisplayName : Issuer;

    [Ignore]
    public string Code
    {
        get => _code;
        private set { if (_code != value) { _code = value; OnPropertyChanged(); } }
    }

    [Ignore]
    public int TimeRemaining
    {
        get => _timeRemaining;
        private set
        {
            if (_timeRemaining != value)
            {
                _timeRemaining = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsExpiringSoon));
            }
        }
    }

    [Ignore]
    public bool IsExpiringSoon => TimeRemaining <= 5;

    /// <summary>Recomputes the displayed code and countdown for the given moment.</summary>
    public void Refresh(DateTime utcNow)
    {
        TimeRemaining = Totp.SecondsRemaining(Period, utcNow);
        try
        {
            string raw = Totp.Generate(new TotpParameters(AccountSecret, Algorithm, Digits, Period), utcNow);
            Code = raw.Length > 4 ? $"{raw[..(raw.Length / 2)]} {raw[(raw.Length / 2)..]}" : raw;
        }
        catch (Exception)
        {
            Code = "Invalid secret";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
