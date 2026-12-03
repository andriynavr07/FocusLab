using FocusLab.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusLab.Infrastructure.SystemServices;

public class CurrentAccount(ILogger<CurrentAccount>? logger = null) : ICurrentAccount
{
    private readonly ILogger<CurrentAccount> _logger = logger ?? NullLogger<CurrentAccount>.Instance;

    public int? AccountId { get; private set; }
    public bool IsSignedIn => AccountId.HasValue;

    public void SignIn(int accountId) => AccountId = accountId;

    public void SignOut()
    {
        if (AccountId is int id)
            _logger.LogInformation("Вихід з акаунта {AccountId}", id);
        AccountId = null;
    }
}
