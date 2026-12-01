namespace GarageStack.Core.Models;

/// <summary>
/// Which of an account's sign-ins still count. Every session cookie carries the generation it was
/// signed in under; "sign out other devices" raises the account's generation and signs only the
/// session that asked in again under the new one, so every older cookie is refused at once.
/// </summary>
public class AccountSession
{
    public long Id { get; set; }

    /// <summary>The account, hashed as for <see cref="UserSettings.AccountKey"/>.</summary>
    public string AccountKey { get; set; } = string.Empty;

    /// <summary>The lowest generation a session cookie may carry. An account without a row is at 0.</summary>
    public int Generation { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
