using System.Reflection;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Core.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Contracts_HasNoProjectOrPackageReferences() =>
        Assert.DoesNotContain(typeof(IMonitorService).Assembly.GetReferencedAssemblies(),
            a => a.Name!.StartsWith("GitWorktreeMonitor") || a.Name.StartsWith("Microsoft."));

    [Fact]
    public void Core_DoesNotReferenceAspNet() =>
        Assert.DoesNotContain(Assembly.Load("GitWorktreeMonitor.Core").GetReferencedAssemblies(),
            a => a.Name!.StartsWith("Microsoft.AspNetCore"));
}
