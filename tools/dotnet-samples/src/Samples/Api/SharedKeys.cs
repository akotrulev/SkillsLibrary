using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace Samples.Api;

public static class SharedKeys
{
    public static IServiceCollection AddSharedKeys(
        this IServiceCollection services, DirectoryInfo folder, X509Certificate2 certificate)
    {
        services.AddDataProtection()
            .SetApplicationName("orders-api")
            .PersistKeysToFileSystem(folder)
            .ProtectKeysWithCertificate(certificate);
        return services;
    }
}
