using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Soenneker.Bradix.Gen.Registrations;

internal static class RegistrationInputs
{
    private static readonly Regex Comments = new(@"@\*[\s\S]*?\*@|<!--[\s\S]*?-->", RegexOptions.CultureInvariant);
    private static readonly Regex RazorTypes = new(
        @"(?:<\s*|@(?:inject|inherits|implements)\s+|\b(?:typeof|nameof)\s*\(\s*|\bnew\s+|\[Inject\]\s+(?:(?:public|private|protected|internal|required)\s+)*)(?:global::)?([A-Z_][\w.]*)",
        RegexOptions.CultureInvariant);

    public static IncrementalValueProvider<HashSet<string>> Create(IncrementalGeneratorInitializationContext context, string suite)
    {
        var files = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) ||
                           Path.GetFileName(file.Path) == suite + "Registrations.graph")
            .Select(static (file, token) => (Graph: file.Path.EndsWith(".graph", StringComparison.Ordinal),
                                            Text: file.GetText(token)?.ToString() ?? ""))
            .Collect();

        var names = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is SimpleNameSyntax name && name.Identifier.ValueText.Length > 0 &&
                                char.IsUpper(name.Identifier.ValueText[0]),
            static (ctx, token) =>
            {
                if (ctx.SemanticModel.GetSymbolInfo(ctx.Node, token).Symbol is not INamedTypeSymbol type ||
                    !type.ContainingNamespace.ToDisplayString().StartsWith("Soenneker.", StringComparison.Ordinal))
                    return null;
                return type.ContainingNamespace.ToDisplayString() + "." + type.MetadataName;
            }).Where(static name => name != null).Collect();

        return files.Combine(names).Select(static (pair, _) => Resolve(pair.Left, pair.Right));
    }

    private static HashSet<string> Resolve(ImmutableArray<(bool Graph, string Text)> files, ImmutableArray<string?> names)
    {
        var edges = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push("*");
        foreach (string? name in names)
            if (name != null)
                pending.Push(name);

        var markup = new HashSet<string>(StringComparer.Ordinal);
        foreach ((bool graph, string text) in files)
        {
            if (!graph)
            {
                foreach (Match match in RazorTypes.Matches(Comments.Replace(text, "")))
                    markup.Add(match.Groups[1].Value);
                continue;
            }

            using var reader = new StringReader(text);
            while (reader.ReadLine() is string line)
            {
                string[] parts = line.Split('|');
                if (line.StartsWith("!", StringComparison.Ordinal))
                    pending.Push(line);
                else
                    edges[parts[0]] = parts;
            }
        }

        foreach (string type in edges.Keys.Concat(edges.Values.SelectMany(static e => e)).Distinct(StringComparer.Ordinal))
        {
            int tick = type.IndexOf('\x60');
            string full = tick < 0 ? type : type.Substring(0, tick);
            if (markup.Contains(full) || markup.Contains(full.Substring(full.LastIndexOf('.') + 1)))
                pending.Push(type);
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        while (pending.Count != 0)
        {
            string next = pending.Pop();
            if (used.Add(next) && edges.TryGetValue(next, out string[] dependencies))
                for (int i = 1; i < dependencies.Length; i++)
                    pending.Push(dependencies[i]);
        }
        return used;
    }
}
