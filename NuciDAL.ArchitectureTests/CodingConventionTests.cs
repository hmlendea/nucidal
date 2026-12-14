using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class CodingConventionTests
    {
        private static readonly Lazy<List<SourceFile>> ProductionFiles = new(SourceLoader.LoadProduction);

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoImplicitVariableDeclarationsAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (VariableDeclarationSyntax declaration in file.Descendants<VariableDeclarationSyntax>())
                {
                    if (declaration.Type.IsVar)
                    {
                        violations.Add(SourceLoader.Describe(file, declaration, "'var' implicit typing is prohibited; use an explicit type."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTernaryExpressionsAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ConditionalExpressionSyntax expression in file.Descendants<ConditionalExpressionSyntax>())
                {
                    // Register documented exemption: CsvFile.GetPropertyFieldValue.
                    if (IsDocumentedExemption(file.Path, expression.SyntaxTree, "GetPropertyFieldValue"))
                    {
                        continue;
                    }

                    violations.Add(SourceLoader.Describe(file, expression, "Ternary conditional expressions are prohibited; use if/else."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTupleTypesAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (TupleTypeSyntax tuple in file.Descendants<TupleTypeSyntax>())
                {
                    violations.Add(SourceLoader.Describe(file, tuple, "Tuple types are prohibited; use a dedicated result type."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTupleExpressionsAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (TupleExpressionSyntax tuple in file.Descendants<TupleExpressionSyntax>())
                {
                    violations.Add(SourceLoader.Describe(file, tuple, "Tuple expressions are prohibited; use a dedicated result type."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoRegionsAreDeclared()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (RegionDirectiveTriviaSyntax region in file.Root.DescendantTrivia().OfType<RegionDirectiveTriviaSyntax>())
                {
                    violations.Add(SourceLoader.Describe(file, region, "#region directives are prohibited."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoNullableDirectivesAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (NullableDirectiveTriviaSyntax directive in file.Root.DescendantTrivia().OfType<NullableDirectiveTriviaSyntax>())
                {
                    violations.Add(SourceLoader.Describe(file, directive, "#nullable directives are prohibited."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoGotoStatementsAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (GotoStatementSyntax statement in file.Descendants<GotoStatementSyntax>())
                {
                    violations.Add(SourceLoader.Describe(file, statement, "'goto' statements are prohibited."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNullComparisonsUsePatternMatching()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (BinaryExpressionSyntax binary in file.Descendants<BinaryExpressionSyntax>())
                {
                    if (!binary.IsKind(SyntaxKind.EqualsExpression) && !binary.IsKind(SyntaxKind.NotEqualsExpression))
                    {
                        continue;
                    }

                    if (IsNullLiteral(binary.Left) || IsNullLiteral(binary.Right))
                    {
                        violations.Add(SourceLoader.Describe(file, binary, "Null comparisons must use 'is null'/'is not null' patterns."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoNullCoalescingOperatorIsUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (BinaryExpressionSyntax binary in file.Descendants<BinaryExpressionSyntax>())
                {
                    if (!binary.IsKind(SyntaxKind.CoalesceExpression))
                    {
                        continue;
                    }

                    // Register documented exemption: CsvFile.GetPropertyOrder.
                    if (IsDocumentedExemption(file.Path, binary.SyntaxTree, "GetPropertyOrder"))
                    {
                        continue;
                    }

                    violations.Add(SourceLoader.Describe(file, binary, "'??' is prohibited; use explicit null handling (??= remains permitted)."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenRethrowsDoNotRethrowCaughtExceptions()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ThrowStatementSyntax statement in file.Descendants<ThrowStatementSyntax>())
                {
                    if (statement.Expression is IdentifierNameSyntax identifier)
                    {
                        CatchClauseSyntax catchClause = statement.Ancestors().OfType<CatchClauseSyntax>().FirstOrDefault();

                        if (catchClause?.Declaration?.Identifier.ValueText == identifier.Identifier.ValueText)
                        {
                            violations.Add(SourceLoader.Describe(file, statement, "Rethrows must use bare 'throw;' to preserve the stack trace."));
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoEmptyCatchBlocksAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (CatchClauseSyntax clause in file.Descendants<CatchClauseSyntax>())
                {
                    if (clause.Block.Statements.Count == 0 && !clause.Block.DescendantTrivia().Any(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)))
                    {
                        violations.Add(SourceLoader.Describe(file, clause, "Empty catch blocks are prohibited."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenMethodsNeverExceedSevenParameters()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                IEnumerable<BaseMethodDeclarationSyntax> methods = file.Descendants<MethodDeclarationSyntax>()
                    .Cast<BaseMethodDeclarationSyntax>()
                    .Concat(file.Descendants<ConstructorDeclarationSyntax>());

                foreach (BaseMethodDeclarationSyntax method in methods)
                {
                    if (method.ParameterList.Parameters.Count > 7)
                    {
                        string methodName = method switch
                        {
                            MethodDeclarationSyntax declaration => declaration.Identifier.ValueText,
                            ConstructorDeclarationSyntax declaration => declaration.Identifier.ValueText,
                            _ => "<method>"
                        };

                        violations.Add(SourceLoader.Describe(file, method, $"Method '{methodName}' declares {method.ParameterList.Parameters.Count} parameters (maximum 7)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoOptionalParametersAreAuthored()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ParameterSyntax parameter in file.Descendants<ParameterSyntax>())
                {
                    if (parameter.Default is null)
                    {
                        continue;
                    }

                    // Documented exemption: CancellationToken defaults on async IO entry points.
                    if (parameter.Type is not null && parameter.Type.ToString() == "CancellationToken")
                    {
                        continue;
                    }

                    violations.Add(SourceLoader.Describe(file, parameter, $"Optional parameter '{parameter.Identifier.ValueText}' is prohibited in authored APIs; use adjacent overloads."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoRefParametersAreAuthored()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ParameterSyntax parameter in file.Descendants<ParameterSyntax>())
                {
                    if (parameter.Modifiers.Any(m => m.IsKind(SyntaxKind.RefKeyword)))
                    {
                        violations.Add(SourceLoader.Describe(file, parameter, $"'ref' parameter '{parameter.Identifier.ValueText}' is prohibited; prefer return values (TryGetValue callbacks are exempt as external signatures)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoPartialTypesAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (TypeDeclarationSyntax type in file.Descendants<TypeDeclarationSyntax>())
                {
                    if (type.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword)))
                    {
                        violations.Add(SourceLoader.Describe(file, type, $"Type '{type.Identifier.ValueText}' must not be 'partial' outside source-generator or host-contract exceptions."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoInitAccessorsAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (AccessorDeclarationSyntax accessor in file.Descendants<AccessorDeclarationSyntax>())
                {
                    if (accessor.IsKind(SyntaxKind.InitAccessorDeclaration))
                    {
                        violations.Add(SourceLoader.Describe(file, accessor, "'init' accessors are prohibited; use { get; set; } or computed => properties."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoPublicConstantsAreDeclared()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (FieldDeclarationSyntax field in file.Descendants<FieldDeclarationSyntax>())
                {
                    if (!field.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword)) || !field.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
                    {
                        continue;
                    }

                    violations.Add(SourceLoader.Describe(file, field, "Public constants use 'public static Type Name => value;' to prevent client-side inlining."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoUnbracedControlFlowBodiesAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (IfStatementSyntax statement in file.Descendants<IfStatementSyntax>())
                {
                    if (statement.Statement is not BlockSyntax &&
                        statement.Statement is not IfStatementSyntax &&
                        statement.Statement is not EmptyStatementSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, statement, "Control-flow bodies require braces on separate lines."));
                    }
                }

                foreach (ForEachStatementSyntax statement in file.Descendants<ForEachStatementSyntax>())
                {
                    if (statement.Statement is not BlockSyntax && statement.Statement is not EmptyStatementSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, statement, "Control-flow bodies require braces on separate lines."));
                    }
                }

                foreach (ForStatementSyntax statement in file.Descendants<ForStatementSyntax>())
                {
                    if (statement.Statement is not BlockSyntax && statement.Statement is not EmptyStatementSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, statement, "Control-flow bodies require braces on separate lines."));
                    }
                }

                foreach (WhileStatementSyntax statement in file.Descendants<WhileStatementSyntax>())
                {
                    if (statement.Statement is not BlockSyntax && statement.Statement is not EmptyStatementSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, statement, "Control-flow bodies require braces on separate lines."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoConstantStringBooleanGuardsUseInstanceEqualsFirst()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (InvocationExpressionSyntax invocation in file.Descendants<InvocationExpressionSyntax>())
                {
                    if (invocation.Expression is MemberAccessExpressionSyntax member &&
                        member.Name.Identifier.ValueText == "Equals" &&
                        member.Expression is LiteralExpressionSyntax literal &&
                        literal.IsKind(SyntaxKind.StringLiteralExpression))
                    {
                        violations.Add(SourceLoader.Describe(file, invocation, "Prefer static string.Equals(a, b) over instance .Equals() for equivalent semantics."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        private static bool IsNullLiteral(ExpressionSyntax expression)
            => expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NullLiteralExpression);

        private static bool IsDocumentedExemption(string path, SyntaxTree tree, string methodName)
        {
            if (!path.EndsWith("CsvFile.cs", StringComparison.Ordinal))
            {
                return false;
            }

            return tree.GetRoot()
                .DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .Any(method => method.Identifier.ValueText == methodName);
        }

    }
}
