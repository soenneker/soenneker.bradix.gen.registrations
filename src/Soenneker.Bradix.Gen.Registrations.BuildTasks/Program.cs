using System;
using System.IO;
using System.Linq;

namespace Soenneker.Bradix.Gen.Registrations.BuildTasks;

internal static class Program
{
    // Run before CoreCompile. Never load or execute consumer assemblies.
    private static void Main(string[] args)
    {
        var graph = new DependencyGraph();
        string[] inputs = File.ReadAllLines(args[0]);
        foreach (string path in inputs.Distinct(StringComparer.Ordinal))
            if (!path.StartsWith('+'))
                graph.Read(path);

        foreach (string item in inputs)
            if (item.StartsWith('+'))
                graph.Include(item[1..]);

        graph.Write(args[1]);
    }
}
