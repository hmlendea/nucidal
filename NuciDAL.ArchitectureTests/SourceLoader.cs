using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NuciDAL.ArchitectureTests
{
    /// <summary>
    /// Loads handwritten C# sources deterministically from explicit project metadata.
    /// </summary>
    internal sealed class SourceFile
    {
        internal SourceFile(string path, SyntaxTree tree)
        {
            Path = path;
            Tree = tree;
            Root = tree.GetRoot();
        }

        internal string Path { get; }

        internal SyntaxTree Tree { get; }

        internal SyntaxNode Root { get; }
    }

    internal static class SourceLoader
    {
        internal static string[] ProductionRoots => [ArchitecturePaths.ProductionSourceRoot];

        internal static string[] TestRoots =>
        [
            Path.GetFullPath(Path.Combine(ArchitecturePaths.ProductionSourceRoot, "..", "NuciDAL.UnitTests")),
            Path.GetFullPath(Path.Combine(ArchitecturePaths.ProductionSourceRoot, "..", "NuciDAL.IntegrationTests"))
        ];

        internal static string[] GetSourceFiles(string root)
            => Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(file))
                .OrderBy(file => file, StringComparer.Ordinal)
                .ToArray();

        internal static List<SourceFile> Load(string[] roots)
        {
            List<SourceFile> files = [];

            foreach (string root in roots)
            {
                foreach (string path in GetSourceFiles(root))
                {
                    SyntaxTree tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);

                    files.Add(new SourceFile(path, tree));
                }
            }

            files.Sort((left, right) => StringComparer.Ordinal.Compare(left.Path, right.Path));

            return files;
        }

        internal static List<SourceFile> LoadProduction()
            => Load(ProductionRoots);

        internal static List<SourceFile> LoadTests()
            => Load(TestRoots);

        internal static IEnumerable<TNode> Descendants<TNode>(this SourceFile file)
            where TNode : SyntaxNode
            => file.Root.DescendantNodes().OfType<TNode>();

        internal static int Line(SyntaxNode node)
            => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

        internal static string Describe(SourceFile file, SyntaxNode node, string message)
            => $"{file.Path}:{Line(node)}: {message}";

        private static bool IsBuildOutput(string file)
            => file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment is "bin" or "obj");
    }
}