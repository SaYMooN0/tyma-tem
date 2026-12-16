using Microsoft.AspNetCore.Identity;

namespace IdentityService.Application.Accounts;

internal static class DependencyInjection
{
    public static IServiceCollection AddAccounts(this IServiceCollection services) {
        services.AddOptions<TeacherRegistrationOptions>().BindConfiguration("TeacherRegistration");
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);
        services.AddSingleton<IPasswordHasher<string>, PasswordHasher<string>>();
        return services.AddSingleton<AccountPasswords>();
    }
}