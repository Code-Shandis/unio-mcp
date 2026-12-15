using System.Reflection;

namespace UNIO.Architecture.Tests;

/// <summary>Executable form of the three-plane rules (docs/architecture/01-three-plane-architecture.md, ADR-0008).</summary>
public class PlaneBoundaryTests
{
    private static string[] Refs(Assembly a) =>
        a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("UNIO.", StringComparison.Ordinal)).ToArray();

    private static readonly Assembly Contracts = typeof(UNIO.Contracts.MessageEnvelope).Assembly;
    private static readonly Assembly Messaging = typeof(UNIO.Messaging.MessageSigner).Assembly;
    private static readonly Assembly Runtime = typeof(UNIO.Runtime.DependencyInjection).Assembly;
    private static readonly Assembly[] Control =
    [
        typeof(UNIO.Domain.Common.Entity<>).Assembly, typeof(UNIO.Application.DependencyInjection).Assembly,
        typeof(UNIO.Infrastructure.DependencyInjection).Assembly, typeof(UNIO.Api.Program).Assembly,
    ];

    [Fact] public void Contracts_depend_on_no_other_UNIO_assembly() => Assert.Empty(Refs(Contracts));

    [Fact] public void Messaging_depends_only_on_Contracts() =>
        Assert.All(Refs(Messaging), r => Assert.Equal("UNIO.Contracts", r));

    [Fact] public void Runtime_cannot_reference_any_control_plane_assembly() =>
        Assert.All(Refs(Runtime), r => Assert.Contains(r, new[] { "UNIO.Contracts", "UNIO.Messaging", "UNIO.Shared" }));

    [Fact] public void Control_plane_cannot_reference_the_runtime_plane() =>
        Assert.All(Control.Append(typeof(UNIO.Messaging.MessageSigner).Assembly), a =>
            Assert.DoesNotContain(Refs(a), r => r.StartsWith("UNIO.Runtime", StringComparison.Ordinal)));

    [Fact] public void Planes_share_only_Contracts_Messaging_and_Shared()
    {
        var controlNames = Control.Select(a => a.GetName().Name!).ToHashSet();
        Assert.DoesNotContain(Refs(Runtime), controlNames.Contains);
    }

    [Fact] public void Runtime_persistence_uses_its_own_schema_not_the_control_schema() =>
        Assert.Equal("runtime", UNIO.Runtime.Persistence.RuntimeDbContext.Schema);

    [Fact] public void Runtime_does_not_reference_control_data_access_libraries_for_control_entities()
    {
        // The runtime may use EF/Npgsql for ITS OWN context, but must not see control entities at all.
        var controlEntityNamespaces = new[] { "UNIO.Domain", "UNIO.Infrastructure.Persistence" };
        var types = Runtime.GetTypes().SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Select(f => f.FieldType));
        Assert.DoesNotContain(types, t => controlEntityNamespaces.Any(ns => t.Namespace?.StartsWith(ns, StringComparison.Ordinal) == true));
    }
}
