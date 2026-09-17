using System.Reflection;
using OrderLab.Catalog.Domain;
using OrderLab.Inventory.Domain;
using OrderLab.Ordering.Domain;
using OrderLab.Payment.Domain;

namespace OrderLab.ArchitectureTests;

public sealed class DependencyTests
{
    [Theory]
    [MemberData(nameof(DomainAssemblies))]
    public void Domain_projects_do_not_reference_outer_layers(Assembly assembly)
    {
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name);

        Assert.DoesNotContain(references, reference => reference is not null &&
            (reference.Contains("Infrastructure", StringComparison.Ordinal) ||
             reference.Contains("Application", StringComparison.Ordinal) ||
             reference.Contains("AspNetCore", StringComparison.Ordinal) ||
             reference.Contains("EntityFrameworkCore", StringComparison.Ordinal) ||
             reference.Contains("Npgsql", StringComparison.Ordinal)));
    }

    public static IEnumerable<object[]> DomainAssemblies()
    {
        yield return [typeof(CatalogDomainAssemblyMarker).Assembly];
        yield return [typeof(OrderingDomainAssemblyMarker).Assembly];
        yield return [typeof(InventoryDomainAssemblyMarker).Assembly];
        yield return [typeof(PaymentDomainAssemblyMarker).Assembly];
    }
}