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
    public sealed class LayoutAndComplexityTests
    {
        private static readonly Lazy<List<SourceFile>> ProductionFiles = new(SourceLoader.LoadProduction);

        [Test]
        public void GivenProductionSources_WhenChecked_ThenMultiClauseConditionsOver72CharactersAreSplit()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (IfStatementSyntax statement in file.Descendants<IfStatementSyntax>())
                {
                    ExpressionSyntax condition = statement.Condition;

                    if (condition is not BinaryExpressionSyntax binary)
                    {
                        continue;
                    }

                    bool isMultiClause = binary.IsKind(SyntaxKind.LogicalAndExpression) ||
                        binary.IsKind(SyntaxKind.LogicalOrExpression);

                    if (!isMultiClause)
                    {
                        continue;
                    }

                    int startLine = condition.GetLocation().GetLineSpan().StartLinePosition.Line;
                    int endLine = condition.GetLocation().GetLineSpan().EndLinePosition.Line;
                    string singleLine = string.Join(" ", condition.ToString().Split('\n').Select(line => line.Trim()));

                    if (startLine == endLine && singleLine.Length > 72)
                    {
                        violations.Add(SourceLoader.Describe(file, condition, $"Multi-clause condition exceeds 72 characters ({singleLine.Length}); split one clause per line."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenParameterListsOver96CharactersAreWrapped()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ParameterListSyntax parameterList in file.Descendants<ParameterListSyntax>())
                {
                    if (parameterList.Parameters.Count <= 1)
                    {
                        continue;
                    }

                    int startLine = parameterList.GetLocation().GetLineSpan().StartLinePosition.Line;
                    int endLine = parameterList.GetLocation().GetLineSpan().EndLinePosition.Line;

                    if (startLine != endLine)
                    {
                        continue;
                    }

                    SyntaxToken openParen = parameterList.OpenParenToken;
                    int lineStart = file.Tree.GetText().Lines[startLine].Start;
                    int signaturePrefixLength = openParen.SpanStart - lineStart;

                    string singleLine = string.Join(", ", parameterList.Parameters.Select(parameter => parameter.ToString()));

                    if (signaturePrefixLength + singleLine.Length + 2 > 96)
                    {
                        violations.Add(SourceLoader.Describe(file, parameterList, $"Parameter list exceeds 96 characters on one line; place every item on its own 4-space-indented line."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoBlankLinesDirectlyInsideBlockDelimiters()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (BlockSyntax block in file.Descendants<BlockSyntax>())
                {
                    if (block.Statements.Count == 0)
                    {
                        continue;
                    }

                    SyntaxToken openBrace = block.OpenBraceToken;
                    SyntaxToken firstToken = block.Statements[0].GetFirstToken();

                    if (firstToken.LeadingTrivia.Any(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)) &&
                        HasBlankLineBetween(file, openBrace, firstToken))
                    {
                        violations.Add(SourceLoader.Describe(file, block, "No blank line is permitted directly after an opening brace."));
                    }

                    SyntaxToken closeBrace = block.CloseBraceToken;
                    SyntaxToken lastToken = block.Statements[^1].GetLastToken();

                    if (HasBlankLineBetween(file, lastToken, closeBrace))
                    {
                        violations.Add(SourceLoader.Describe(file, block, "No blank line is permitted directly before a closing brace."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenExactlyOneBlankLineSeparatesMethods()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string[] lines = File.ReadAllText(file.Path).Split('\n');

                foreach (TypeDeclarationSyntax type in file.Descendants<TypeDeclarationSyntax>())
                {
                    for (int index = 0; index < type.Members.Count - 1; index++)
                    {
                        MemberDeclarationSyntax current = type.Members[index];
                        MemberDeclarationSyntax next = type.Members[index + 1];

                        if (current is FieldDeclarationSyntax || next is FieldDeclarationSyntax)
                        {
                            continue;
                        }

                        // Last line of the current member (0-based line index of its closing token).
                        int currentEndLine = current.GetLocation().GetLineSpan().EndLinePosition.Line;

                        // First line of the next member including its documentation comments:
                        // walk backwards from the member's first token over '///' lines.
                        int memberLine = next.GetLocation().GetLineSpan().StartLinePosition.Line;
                        int nextStartLine = memberLine;

                        while (nextStartLine > 0 &&
                            lines[nextStartLine - 1].TrimStart().StartsWith("///", StringComparison.Ordinal))
                        {
                            nextStartLine--;
                        }

                        int blankLines = nextStartLine - currentEndLine - 1;

                        if (blankLines != 1)
                        {
                            violations.Add(SourceLoader.Describe(file, next, $"Exactly one blank line must separate '{next}' from the preceding member (found {blankLines})."));
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations.Take(20)));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoLineEndsWithTrailingWhitespace()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string[] lines = File.ReadAllText(file.Path).Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    string line = lines[index].TrimEnd('\r');

                    if (line.Length > 0 && line[^1] == ' ' || line.Length > 0 && line[^1] == '\t')
                    {
                        violations.Add($"{file.Path}:{index + 1}: Trailing whitespace is prohibited.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenIndentationIsFourSpacesPerLevel()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string[] lines = File.ReadAllText(file.Path).Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    string line = lines[index].TrimEnd('\r');

                    if (line.Length == 0 || line.TrimStart().StartsWith("///", StringComparison.Ordinal) || line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int spaces = line.Length - line.TrimStart(' ').Length;

                    if (line.StartsWith("\t", StringComparison.Ordinal))
                    {
                        violations.Add($"{file.Path}:{index + 1}: Tabs are prohibited; use four spaces per indentation level.");
                    }
                    else if (spaces % 4 != 0)
                    {
                        violations.Add($"{file.Path}:{index + 1}: Indentation of {spaces} spaces is not a multiple of four.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenBooleanExpressionsDoNotMixAndOrOperators()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (IfStatementSyntax statement in file.Descendants<IfStatementSyntax>())
                {
                    bool hasAnd = statement.Condition.DescendantNodesAndSelf()
                        .OfType<BinaryExpressionSyntax>()
                        .Any(binary => binary.IsKind(SyntaxKind.LogicalAndExpression));
                    bool hasOr = statement.Condition.DescendantNodesAndSelf()
                        .OfType<BinaryExpressionSyntax>()
                        .Any(binary => binary.IsKind(SyntaxKind.LogicalOrExpression));

                    // Documented exemption: CsvFile.ReadLine field-count guard is a single
                    // structural condition ('too few || too many with non-blank trailing').
                    bool isCsvFieldCountGuard = file.Path.EndsWith("CsvFile.cs", StringComparison.Ordinal) &&
                        statement.Condition.Ancestors().OfType<MethodDeclarationSyntax>()
                            .Any(method => method.Identifier.ValueText == "ReadLine");

                    if (hasAnd && hasOr && !isCsvFieldCountGuard)
                    {
                        violations.Add(SourceLoader.Describe(file, statement.Condition, "Boolean expressions must never mix '&&' and '||'; extract named predicates."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoNegatedMultiClauseLambdasAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (SimpleLambdaExpressionSyntax lambda in file.Descendants<SimpleLambdaExpressionSyntax>())
                {
                    bool lambdaContainsNegation = lambda.Body.DescendantNodesAndSelf()
                        .OfType<PrefixUnaryExpressionSyntax>()
                        .Any(prefix => prefix.IsKind(SyntaxKind.LogicalNotExpression));

                    if (!lambdaContainsNegation)
                    {
                        continue;
                    }

                    bool isNegated = lambda.Parent is ArgumentSyntax argument &&
                        argument.Parent is ArgumentListSyntax argumentList &&
                        argumentList.Parent is InvocationExpressionSyntax invocation &&
                        invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Name.Identifier.ValueText is "Any" or "All";

                    // Only flag '!Any(x => !...)' / negated multi-clause lambdas.
                    if (isNegated && lambda.Body is BinaryExpressionSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, lambda, "Never negate a call whose lambda contains a negation; use positive forms such as All(predicate)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenCognitiveComplexityStaysWithinFifteen()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    int complexity = ComputeCognitiveComplexity(method);

                    if (complexity > 15)
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Method '{method.Identifier.ValueText}' has cognitive complexity {complexity} (maximum 15)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenInheritanceDepthStaysWithinFive()
        {
            List<string> violations = [];

            foreach (TypeDeclarationSyntax type in ProductionFiles.Value
                .SelectMany(file => file.Descendants<ClassDeclarationSyntax>()))
            {
                int depth = 0;
                SyntaxNode? current = type;

                while (current is TypeDeclarationSyntax declaration)
                {
                    depth++;
                    current = declaration.Parent;

                    while (current is not null && current is not TypeDeclarationSyntax)
                    {
                        current = current.Parent;
                    }
                }

                if (depth > 5)
                {
                    violations.Add(SourceLoader.Describe(type.SyntaxTree.GetRoot() is SyntaxNode root && type.SyntaxTree.FilePath.Length > 0 ? FindFile(type) : null!, type, $"Type '{type.Identifier.ValueText}' inheritance depth {depth} exceeds 5."));
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        private static SourceFile FindFile(SyntaxNode node)
            => ProductionFiles.Value.First(file => file.Root == node.SyntaxTree.GetRoot() || file.Tree == node.SyntaxTree);

        private static bool HasBlankLineBetween(SourceFile file, SyntaxToken left, SyntaxToken right)
        {
            int leftLine = left.GetLocation().GetLineSpan().EndLinePosition.Line;
            int rightLine = right.GetLocation().GetLineSpan().StartLinePosition.Line;

            return rightLine - leftLine > 1;
        }

        private static int ComputeCognitiveComplexity(MethodDeclarationSyntax method)
        {
            int complexity = 0;

            foreach (SyntaxNode node in method.DescendantNodes())
            {
                complexity += node switch
                {
                    IfStatementSyntax => 1,
                    ForStatementSyntax => 1,
                    ForEachStatementSyntax => 1,
                    WhileStatementSyntax => 1,
                    DoStatementSyntax => 1,
                    SwitchStatementSyntax => 1,
                    CatchClauseSyntax => 1,
                    ConditionalExpressionSyntax => 1,
                    BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) ||
                        binary.IsKind(SyntaxKind.LogicalOrExpression) => 1,
                    _ => 0
                };
            }

            return complexity;
        }

    }
}
