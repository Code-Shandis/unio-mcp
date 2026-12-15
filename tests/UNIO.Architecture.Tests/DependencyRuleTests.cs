using System.Reflection;

namespace UNIO.Architecture.Tests;

/// <summary>Executable form of the Clean Architecture dependency rule (see docs/architecture).</summary>
public class DependencyRuleTests
{
    private static string[] Refs(Assembly a) => a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("UNIO.", StringComparison.Ordinal)).ToArray();

    [Fact] public void Domain_depends_only_on_Shared() =>
        Assert.All(Refs(typeof(UNIO.Domain.Common.Entity<>).Assembly), r => Assert.Equal("UNIO.Shared", r));

    [Fact] public void Application_depends_only_on_Domain_and_Shared() =>
        Assert.All(Refs(typeof(UNIO.Application.DependencyInjection).Assembly), r => Assert.Contains(r, new[] { "UNIO.Domain", "UNIO.Shared" }));

    [Fact] public void Infrastructure_does_not_depend_on_Api_or_Workers() =>
        Assert.DoesNotContain(Refs(typeof(UNIO.Infrastructure.DependencyInjection).Assembly), r => r is "UNIO.Api" or "UNIO.Workers");

    [Fact] public void Domain_and_Application_do_not_reference_EF_Redis_or_AspNet()
    {
        string[] banned = ["Microsoft.EntityFrameworkCore", "Npgsql", "StackExchange.Redis", "Microsoft.AspNetCore"];
        foreach (var asm in new[] { typeof(UNIO.Domain.Common.Entity<>).Assembly, typeof(UNIO.Application.DependencyInjection).Assembly })
            Assert.DoesNotContain(asm.GetReferencedAssemblies(), r => banned.Any(b => r.Name!.StartsWith(b, StringComparison.Ordinal)));
    }

    [Fact] public void Every_tenant_owned_aggregate_implements_ITenantOwned() =>
        Assert.All(typeof(UNIO.Domain.McpServers.McpServer).Assembly.GetTypes().Where(t => t.Namespace?.StartsWith("UNIO.Domain", StringComparison.Ordinal) == true
                && t.BaseType is { IsGenericType: true } b && b.GetGenericTypeDefinition() == typeof(UNIO.Domain.Common.AggregateRoot<>)),
            t => Assert.True(typeof(UNIO.Domain.Common.ITenantOwned).IsAssignableFrom(t), $"{t.Name} must be tenant-owned"));
}
