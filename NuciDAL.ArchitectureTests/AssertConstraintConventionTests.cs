using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class AssertConstraintConventionTests
    {
        private static readonly Lazy<List<SourceFile>> TestFiles = new(SourceLoader.LoadTests);

        [Test]
        public void GivenTestSources_WhenChecked_ThenIsTrueAndIsFalseConstraintsAreNotUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                string text = File.ReadAllText(file.Path);

                if (text.Contains("Is.True", StringComparison.Ordinal) || text.Contains("Is.False", StringComparison.Ordinal))
                {
                    violations.Add($"{file.Path}: Use Assert.That(...) without ', Is.True'/', Is.False'; negate the expression for false expectations.");
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenBooleanAssertionsUseBareConstraintForm()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                foreach (InvocationExpressionSyntax invocation in file.Descendants<InvocationExpressionSyntax>())
                {
                    string invocationText = invocation.ToString();

                    if (invocationText.StartsWith("Assert.That(", StringComparison.Ordinal) &&
                        (invocationText.Contains("Is.True", StringComparison.Ordinal) ||
                         invocationText.Contains("Is.False", StringComparison.Ordinal)))
                    {
                        violations.Add(SourceLoader.Describe(file, invocation, "Boolean assertions must use Assert.That(...) without Is.True/Is.False."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }
    }
}
