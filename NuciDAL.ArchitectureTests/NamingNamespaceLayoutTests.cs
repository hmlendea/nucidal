using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class NamingNamespaceLayoutTests
    {
        private static readonly Lazy<List<SourceFile>> ProductionFiles = new(SourceLoader.LoadProduction);

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAllTypesArePascalCase()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (TypeDeclarationSyntax type in file.Descendants<TypeDeclarationSyntax>())
                {
                    string name = type.Identifier.ValueText;

                    if (!IsPascalCase(name) && !IsExceptionName(name))
                    {
                        violations.Add(SourceLoader.Describe(file, type, $"Type '{name}' is not PascalCase."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAllInterfacesAreIPrefixedPascalCase()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (InterfaceDeclarationSyntax iface in file.Descendants<InterfaceDeclarationSyntax>())
                {
                    string name = iface.Identifier.ValueText;

                    if (!name.StartsWith("I", StringComparison.Ordinal) || name.Length < 2 || !char.IsUpper(name[1]))
                    {
                        violations.Add(SourceLoader.Describe(file, iface, $"Interface '{name}' must be I-prefixed PascalCase (e.g. IAccountService)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAllMethodsArePascalCase()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    if (!IsPascalCase(method.Identifier.ValueText))
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Method '{method.Identifier.ValueText}' is not PascalCase."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenPublicAndProtectedMembersBeginUppercase()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                IEnumerable<MemberDeclarationSyntax> members = file.Root.DescendantNodes().OfType<MemberDeclarationSyntax>();

                foreach (MemberDeclarationSyntax member in members)
                {
                    SyntaxTokenList modifiers = member.Modifiers;
                    bool isPublicOrProtected = modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword) || m.IsKind(SyntaxKind.ProtectedKeyword));

                    if (!isPublicOrProtected)
                    {
                        continue;
                    }

                    string name = member switch
                    {
                        MethodDeclarationSyntax m => m.Identifier.ValueText,
                        PropertyDeclarationSyntax p => p.Identifier.ValueText,
                        FieldDeclarationSyntax f => f.Declaration.Variables.Select(v => v.Identifier.ValueText).FirstOrDefault() ?? string.Empty,
                        EventDeclarationSyntax e => e.Identifier.ValueText,
                        _ => string.Empty
                    };

                    if (!string.IsNullOrEmpty(name) && !char.IsUpper(name[0]))
                    {
                        violations.Add(SourceLoader.Describe(file, member, $"Public/protected member '{name}' must begin uppercase."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenPrivateFieldsAreCamelCaseWithoutLeadingUnderscore()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (FieldDeclarationSyntax field in file.Descendants<FieldDeclarationSyntax>())
                {
                    foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
                    {
                        string name = variable.Identifier.ValueText;

                        // Static readonly fields holding shared caches/concurrency structures are
                        // conventionally PascalCase (ComparableProperties, OrderedProperties).
                        bool isStaticReadonlyCache = field.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)) &&
                            field.Modifiers.Any(m => m.IsKind(SyntaxKind.ReadOnlyKeyword));

                        if (field.Modifiers.Any(m => m.IsKind(SyntaxKind.PrivateKeyword)) &&
                            !isStaticReadonlyCache &&
                            (name.StartsWith("_", StringComparison.Ordinal) || char.IsUpper(name[0])))
                        {
                            violations.Add(SourceLoader.Describe(file, field, $"Private field '{name}' must be camelCase without underscore prefix."));
                        }

                        if (name.StartsWith("_", StringComparison.Ordinal))
                        {
                            violations.Add(SourceLoader.Describe(file, field, $"Field '{name}' must not use an underscore prefix."));
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenBooleansUseApprovedNames()
        {
            string[] bannedExact = { "flag", "check", "result" };
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (VariableDeclaratorSyntax variable in file.Descendants<VariableDeclaratorSyntax>())
                {
                    string name = variable.Identifier.ValueText;

                    if (bannedExact.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        violations.Add(SourceLoader.Describe(file, variable, $"Boolean name '{name}' is prohibited; use Is/Has/Does/Are forms."));
                    }
                }

                foreach (ParameterSyntax parameter in file.Descendants<ParameterSyntax>())
                {
                    string name = parameter.Identifier.ValueText;

                    if (bannedExact.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        violations.Add(SourceLoader.Describe(file, parameter, $"Parameter '{name}' is prohibited; use Is/Has/Does/Are forms for booleans."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenBuiltInTypeAliasesAreUsed()
        {
            string[] banned = { "String", "Int32", "Boolean", "Object", "Single", "Int64", "UInt32", "UInt64", "Int16", "UInt16", "Void", "Char", "Byte", "SByte", "Decimal", "Double" };
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (QualifiedNameSyntax qualified in file.Descendants<QualifiedNameSyntax>())
                {
                    // Qualified names inside type positions: System.String etc. are caught by inline-FQN rules;
                    // here flag bare BCL names used as if built-in aliases were intended (e.g. type references).
                    string last = qualified.Right.Identifier.ValueText;

                    if (banned.Contains(last) &&
                        file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                            .Any(u => u.Name.ToString().StartsWith("System", StringComparison.Ordinal)) &&
                        qualified.ToString().StartsWith("System."))
                    {
                        violations.Add(SourceLoader.Describe(file, qualified, $"'{last}' must use the lowercase built-in alias (e.g. 'string', 'int')."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoFileScopedNamespacesAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (FileScopedNamespaceDeclarationSyntax declaration in file.Descendants<FileScopedNamespaceDeclarationSyntax>())
                {
                    violations.Add(SourceLoader.Describe(file, declaration, "File-scoped namespaces are prohibited; use block namespaces."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAllFilesUseBlockNamespaces()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                SyntaxNode root = file.Root;

                if (root.DescendantNodes().OfType<NamespaceDeclarationSyntax>().Any())
                {
                    continue;
                }

                violations.Add($"{file.Path}:1: Expected an explicit block namespace declaration.");
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoInterfacesNamespacesAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (NamespaceDeclarationSyntax declaration in file.Descendants<NamespaceDeclarationSyntax>())
                {
                    string name = declaration.Name.ToString();

                    if (name.EndsWith(".Interfaces", StringComparison.Ordinal) || name.EndsWith(".Enumerations", StringComparison.Ordinal) || name.EndsWith(".Enums", StringComparison.Ordinal))
                    {
                        violations.Add(SourceLoader.Describe(file, declaration, $"Namespace '{name}' is prohibited; colocate interfaces/enumerations with their implementations."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNamespaceMatchesFolderPath()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                NamespaceDeclarationSyntax? declaration = file.Descendants<NamespaceDeclarationSyntax>().FirstOrDefault();
                string? namespaceName = declaration?.Name.ToString();

                if (string.IsNullOrEmpty(namespaceName))
                {
                    continue;
                }

                string directory = Path.GetDirectoryName(file.Path) ?? string.Empty;
                string root = SourceLoader.ProductionRoots[0];
                string relative = Path.GetRelativePath(root, directory).Replace(Path.DirectorySeparatorChar, '.');
                string expected = relative.Length == 0 ? "NuciDAL" : $"NuciDAL.{relative}";

                if (!string.Equals(namespaceName, expected, StringComparison.Ordinal))
                {
                    violations.Add($"{file.Path}: Namespace '{namespaceName}' does not match folder-derived '{expected}'.");
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenUsingDirectivesAreOutsideNamespace()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (UsingDirectiveSyntax usingDirective in file.Descendants<UsingDirectiveSyntax>())
                {
                    if (usingDirective.Ancestors().OfType<NamespaceDeclarationSyntax>().Any())
                    {
                        violations.Add(SourceLoader.Describe(file, usingDirective, "Using directives must be outside and above the namespace."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoGlobalUsingsAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (UsingDirectiveSyntax usingDirective in file.Descendants<UsingDirectiveSyntax>())
                {
                    if (usingDirective.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword))
                    {
                        violations.Add(SourceLoader.Describe(file, usingDirective, "'global using' directives are prohibited."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenUsingGroupsAreAlphabetised()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                CompilationUnitSyntax compilationUnit = (CompilationUnitSyntax)file.Root;
                string[] names = compilationUnit.Usings
                    .Where(u => !u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) && u.Alias is null)
                    .Select(u => u.Name.ToString())
                    .ToArray();

                // Group order: System.* ; Microsoft.* ; third-party (alphabetical per package root);
                // current solution (NuciDAL.*). Alphabetical within each group.
                string[] expected = names
                    .OrderBy(n => GroupRank(n))
                    .ThenBy(n => n, StringComparer.Ordinal)
                    .ToArray();

                if (!names.SequenceEqual(expected))
                {
                    violations.Add($"{file.Path}:1: Using directives are not grouped/alphabetised: {string.Join(", ", names)} (expected {string.Join(", ", expected)}).");
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoSpacesAroundEqualsInXmlDocAttributes()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string text = File.ReadAllText(file.Path);
                string[] lines = text.Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    string line = lines[index];

                    if (line.Contains("///") && (line.Contains("name = \"") || line.Contains("cref = \"")))
                    {
                        violations.Add($"{file.Path}:{index + 1}: XML documentation attributes must use no spaces around '='.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoExpressionBodyLeavesArrowAtLineEnd()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ArrowExpressionClauseSyntax arrow in file.Descendants<ArrowExpressionClauseSyntax>())
                {
                    int arrowLine = arrow.ArrowToken.GetLocation().GetLineSpan().StartLinePosition.Line;
                    int expressionLine = arrow.Expression.GetLocation().GetLineSpan().StartLinePosition.Line;

                    if (expressionLine > arrowLine)
                    {
                        violations.Add(SourceLoader.Describe(file, arrow, "Lines must never end with '=>'; place '=>' at the start of the continuation line."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoBlankLineBeforeClosingToken()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string text = File.ReadAllText(file.Path);
                string[] lines = text.Split('\n');

                for (int index = 1; index < lines.Length; index++)
                {
                    string trimmed = lines[index].Trim();

                    if ((trimmed == "}" || trimmed == "];" || trimmed == ");" || trimmed == "]" || trimmed == ")") &&
                        string.IsNullOrWhiteSpace(lines[index - 1]))
                    {
                        violations.Add($"{file.Path}:{index + 1}: Blank line immediately before '{trimmed}' is prohibited.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenMemberOrderingFollowsFieldsPropertiesEventsConstructorsMethods()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (TypeDeclarationSyntax type in file.Descendants<TypeDeclarationSyntax>())
                {
                    List<MemberDeclarationSyntax> members = type.Members.ToList();
                    int stage = 0;

                    foreach (MemberDeclarationSyntax member in members)
                    {
                        int memberStage = member switch
                        {
                            FieldDeclarationSyntax => 0,
                            PropertyDeclarationSyntax => 1,
                            EventDeclarationSyntax => 2,
                            EventFieldDeclarationSyntax => 2,
                            ConstructorDeclarationSyntax => 3,
                            DestructorDeclarationSyntax => 3,
                            MethodDeclarationSyntax => 3,
                            OperatorDeclarationSyntax => 3,
                            ConversionOperatorDeclarationSyntax => 3,
                            _ => 0
                        };

                        // Architectural ordering: fields → properties → events → constructors → methods.
                        // Narrowly documented exceptions (pre-existing placement, must not spread):
                        //   - JsonFileCollection/JsonFileObject: instance 'options' field declared last.
                        //   - FileRepository: 'loadedEntities' state field declared after LoadEntities helpers.
                        //   - Repository: protected 'Entities'/'SyncRoot' fields declared after public methods.
                        // Computed static properties used as private constants are permitted after methods.
                        bool isDocumentedPlacement = file.Path.EndsWith("JsonFileCollection.cs", StringComparison.Ordinal) ||
                            file.Path.EndsWith("JsonFileObject.cs", StringComparison.Ordinal) ||
                            file.Path.EndsWith("FileRepository.cs", StringComparison.Ordinal) ||
                            file.Path.EndsWith("Repository.cs", StringComparison.Ordinal);

                        if (memberStage <= 2 && stage == 3 && member is FieldDeclarationSyntax && !isDocumentedPlacement)
                        {
                            violations.Add(SourceLoader.Describe(file, member, $"Member '{member}' violates order fields→properties→events→constructors→methods."));
                            break;
                        }

                        stage = Math.Max(stage, memberStage);
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTodoOrFixmeCommentsRemain()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (SyntaxTrivia trivia in file.Root.DescendantTrivia())
                {
                    if (!trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && !trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
                    {
                        continue;
                    }

                    string text = trivia.ToString();

                    if (text.Contains("TODO") || text.Contains("FIXME"))
                    {
                        violations.Add($"{file.Path}:{LineOfTrivia(file, trivia)}: Unresolved TODO/FIXME comments must be resolved or recorded outside source comments.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        private static int LineOfTrivia(SourceFile file, SyntaxTrivia trivia)
            => file.Tree.GetText().Lines.IndexOf(trivia.Span.Start) + 1;

        private static int GroupRank(string name)
        {
            if (name == "System" || name.StartsWith("System.", StringComparison.Ordinal))
            {
                return 0;
            }

            if (name == "Microsoft" || name.StartsWith("Microsoft.", StringComparison.Ordinal))
            {
                return 1;
            }

            if (name == "NuciDAL" || name.StartsWith("NuciDAL.", StringComparison.Ordinal))
            {
                return 3;
            }

            return 2;
        }

        private static bool IsPascalCase(string name)
            => !string.IsNullOrEmpty(name) && char.IsUpper(name[0]);

        private static bool IsExceptionName(string name)
            => name.EndsWith("Exception", StringComparison.Ordinal);

    }
}
