using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core;

namespace Soenneker.Bradix.Gen.Registrations.Tests;

public sealed class BradixRegistrationsTests
{
    [Test]
    public void Registers_nested_components_and_CSharp_references_only()
    {
        var services = new ServiceCollection();
        services.AddGeneratedBradixAsScoped();
        services.AddGeneratedBradixAsScoped();
        _ = typeof(ILabelInterop);

        foreach (string name in new[] { "ISelectInterop", "IDelegatedInteractionInterop", "IDismissableLayerInterop", "ILabelInterop", "IPopperInterop", "IFloatingUiInterop", "IModuleImportUtil" })
            if (services.Count(item => item.ServiceType.Name == name) != 1)
                throw new InvalidOperationException(name);

        if (services.Any(item => item.ServiceType.Name is "IToastInterop" or "IBradixSuiteInterop"))
            throw new InvalidOperationException("Unrelated features were registered.");
    }
}
