using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Soenneker.Bradix.Gen.Registrations;

internal static class BradixServices
{
    public static void Append(StringBuilder source, HashSet<string> used, bool quarkPortal = false)
    {
        if (used.Contains("Soenneker.Blazor.Interops.Floating.Abstract.IFloatingUiInterop"))
            source.AppendLine("        services.AddFloatingUiInteropAsScoped();");
        else if (!quarkPortal && used.Contains("Soenneker.Blazor.Utils.ModuleImport.Abstract.IModuleImportUtil"))
            source.AppendLine("        services.AddModuleImportUtilAsScoped();");

        foreach (string pair in used.Where(name => name.StartsWith("=", StringComparison.Ordinal)).OrderBy(name => name, StringComparer.Ordinal))
        {
            string[] types = pair.Substring(1).Split(',');
            string implementation = quarkPortal && types[0] == "IPortalInterop" ? "QuarkPortalInterop" : types[1];
            source.Append("        services.TryAddScoped<").Append(types[0]).Append(", ").Append(implementation).AppendLine(">();");
        }
    }
}
