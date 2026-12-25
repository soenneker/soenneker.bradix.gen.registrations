using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace Soenneker.Bradix.Gen.Registrations.BuildTasks;

internal sealed class DependencyGraph
{
    // Edges point from a type to its dependencies. Special nodes describe the application
    // roots (*), suite identities (!), DI pairs (=) and feature registrar methods (+).
    private readonly SortedDictionary<string, SortedSet<string>> _edges = new(StringComparer.Ordinal);
    private readonly HashSet<string> _suites = new(StringComparer.Ordinal);

    private static bool Suite(string name) => name is "Soenneker.Bradix.Suite" or "Soenneker.Quark.Suite";

    public void Read(string path)
    {
        if (!File.Exists(path) || !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return;

        ModuleDefinition module;
        try
        {
            module = ModuleDefinition.ReadModule(path);
        }
        catch (BadImageFormatException)
        {
            return; // Native runtime asset.
        }

        using (module)
        {
            string assembly = module.Assembly.Name.Name;
            if (!Suite(assembly))
            {
                // Referenced component libraries can contain routable pages with no direct call site.
                if (module.AssemblyReferences.Any(a => Suite(a.Name)))
                    foreach (TypeReference reference in module.GetTypeReferences())
                        Link("*", reference);
                return;
            }

            if (module.Assembly.CustomAttributes.Any(a => a.AttributeType.Name == "ReferenceAssemblyAttribute") ||
                !_suites.Add(assembly))
                return;

            foreach (TypeDefinition type in module.Types)
                ReadType(type.FullName, type);
        }
    }

    private void ReadType(string owner, TypeDefinition type)
    {
        Link(owner, type.BaseType);
        foreach (FieldDefinition field in type.Fields)
            Link(owner, field.FieldType);
        foreach (PropertyDefinition property in type.Properties)
            Link(owner, property.PropertyType);

        foreach (MethodDefinition method in type.Methods)
        {
            foreach (ParameterDefinition parameter in method.Parameters)
                Link(owner, parameter.ParameterType);
            if (!method.HasBody)
                continue;

            foreach (var instruction in method.Body.Instructions)
            {
                switch (instruction.Operand)
                {
                    case TypeReference reference:
                        Link(owner, reference);
                        break;
                    case GenericInstanceMethod call:
                        if (type.Name.EndsWith("Registrar", StringComparison.Ordinal) &&
                            call.Name is "TryAddScoped" or "AddScoped" && call.GenericArguments.Count == 2)
                        {
                            string service = call.GenericArguments[0].FullName;
                            Link(service, call.GenericArguments[1]);
                            if (type.FullName == "Soenneker.Bradix.BradixSuiteRegistrar")
                                AddEdge(service, "=" + call.GenericArguments[0].Name + "," + call.GenericArguments[1].Name);
                            else if (method.Name.StartsWith("AddQuark", StringComparison.Ordinal) && method.Name != "AddQuarkSuiteAsScoped")
                                AddEdge(service, "+" + method.Name);
                        }
                        foreach (TypeReference argument in call.GenericArguments)
                            Link(owner, argument);
                        Link(owner, call.DeclaringType);
                        break;
                    case MemberReference member:
                        Link(owner, member.DeclaringType);
                        break;
                }
            }
        }

        // Razor fragments and async state machines live in compiler-generated nested types.
        foreach (TypeDefinition nested in type.NestedTypes)
            ReadType(owner, nested);
    }

    private void Link(string owner, TypeReference? reference)
    {
        if (reference is null or GenericParameter)
            return;
        if (reference is GenericInstanceType generic)
            foreach (TypeReference argument in generic.GenericArguments)
                Link(owner, argument);

        TypeReference type = reference.GetElementType();
        if (!type.Namespace.StartsWith("Soenneker.", StringComparison.Ordinal) || type.FullName == owner)
            return;
        AddEdge(owner, type.FullName);
    }

    private void AddEdge(string owner, string dependency)
    {
        if (!_edges.TryGetValue(owner, out SortedSet<string>? edges))
            _edges.Add(owner, edges = new(StringComparer.Ordinal));
        edges.Add(dependency);
    }

    public void Include(string type)
    {
        if (!_edges.ContainsKey(type))
            throw new InvalidDataException($"Unknown registration type '{type}'. Use its fully qualified metadata name.");

        AddEdge("*", type);
    }

    public void Write(string path)
    {
        using var writer = new StreamWriter(path);
        foreach (string suite in _suites.Order(StringComparer.Ordinal))
            writer.WriteLine("!" + suite);
        foreach ((string owner, SortedSet<string> edges) in _edges)
            writer.WriteLine(owner + "|" + string.Join('|', edges));
    }
}
