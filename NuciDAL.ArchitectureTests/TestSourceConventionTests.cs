using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class TestSourceConventionTests
    {
        private static readonly Lazy<List<SourceFile>> TestFiles = new(SourceLoader.LoadTests);

        [Test]
        public void GivenTestProjects_WhenChecked_ThenAllProjectsTargetNet10()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects())
            {
                string targetFramework = project.Descendants("TargetFramework").Single().Value;

                Assert.That(targetFramework, Is.EqualTo("net10.0"), $"{projectPath} must target net10.0.");
            }
        }

        [Test]
        public void GivenTestProjects_WhenChecked_ThenImplicitUsingsAreDisabledEverywhere()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects())
            {
                string? implicitUsings = project.Descendants("ImplicitUsings").SingleOrDefault()?.Value;

                Assert.That(implicitUsings, Is.EqualTo("disable"), $"{projectPath} must disable implicit usings.");
            }
        }

        [Test]
        public void GivenTestProjects_WhenChecked_ThenLangVersionIsLatestEverywhere()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects())
            {
                string? langVersion = project.Descendants("LangVersion").SingleOrDefault()?.Value;

                Assert.That(langVersion, Is.EqualTo("latest"), $"{projectPath} must use the latest language version.");
            }
        }

        [Test]
        public void GivenTestPackages_WhenChecked_ThenPackageReferencesAreAlphabetical()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects())
            {
                string[] packages = project.Descendants("PackageReference")
                    .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
                    .ToArray();

                Assert.That(packages, Is.EqualTo(packages.OrderBy(package => package, StringComparer.Ordinal).ToArray()),
                    $"{projectPath}: package references must be alphabetical.");
            }
        }

        [Test]
        public void GivenTestProjects_WhenChecked_ThenNullableIsEnabled()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects())
            {
                string? nullable = project.Descendants("Nullable").SingleOrDefault()?.Value;

                Assert.That(nullable, Is.EqualTo("enable"), $"{projectPath} must declare <Nullable>enable</Nullable>.");
            }
        }

        [Test]
        public void GivenTestProjects_WhenChecked_ThenNoXunitIsUsed()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects())
            {
                string[] packages = project.Descendants("PackageReference")
                    .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
                    .ToArray();

                Assert.That(packages.Any(package => package.Contains("xunit", StringComparison.OrdinalIgnoreCase)), Is.False,
                    $"{projectPath} must not reference xunit (NUnit is the project framework).");
            }

            foreach (SourceFile file in TestFiles.Value)
            {
                foreach (UsingDirectiveSyntax usingDirective in file.Descendants<UsingDirectiveSyntax>())
                {
                    Assert.That(usingDirective.Name.ToString().Contains("Xunit", StringComparison.Ordinal), Is.False,
                        $"{file.Path} must not use Xunit.");
                }
            }
        }

        [Test]
        public void GivenUnitTests_WhenChecked_ThenTestMethodNamesFollowGivenWhenThen()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                if (!file.Path.Contains("NuciDAL.UnitTests", StringComparison.Ordinal) &&
                    !file.Path.Contains("NuciDAL.IntegrationTests", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    if (!HasTestAttribute(method))
                    {
                        continue;
                    }

                    string name = method.Identifier.ValueText;

                    if (name is "SetUp" or "TearDown" or "OneTimeSetUp" or "OneTimeTearDown")
                    {
                        continue;
                    }

                    if (!name.Contains("_When", StringComparison.Ordinal) ||
                        !name.StartsWith("Given", StringComparison.Ordinal) ||
                        !name.Contains("_Then", StringComparison.Ordinal))
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Test method '{name}' must follow Given[x]_When[y]_Then[z]."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenBusinessUnitTests_WhenChecked_ThenEveryTestHasAnAssertion()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    if (!HasTestAttribute(method) && !HasTestCaseAttribute(method))
                    {
                        continue;
                    }

                    string bodyText = method.ToString();

                    if (!bodyText.Contains("Assert.", StringComparison.Ordinal) &&
                        !bodyText.Contains(".Verify(", StringComparison.Ordinal) &&
                        !bodyText.Contains("ExpectedResult", StringComparison.Ordinal) &&
                        !bodyText.Contains("Assert.Throws", StringComparison.Ordinal))
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Test '{method.Identifier.ValueText}' contains no assertion, Moq verification, or ExpectedResult."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenUnitTests_WhenChecked_ThenOldStyleAssertsAreNotUsed()
        {
            string[] banned = { "Assert.AreEqual", "Assert.AreNotEqual", "Assert.IsTrue", "Assert.IsFalse", "Assert.IsNotNull", "Assert.IsNull" };
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                string text = File.ReadAllText(file.Path);

                foreach (string token in banned)
                {
                    if (text.Contains(token, StringComparison.Ordinal))
                    {
                        violations.Add($"{file.Path}: '{token}' is prohibited; use Assert.That(...) constraints.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenUnitTests_WhenChecked_ThenReflectionIsNotUsedAgainstNonPublicCode()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                string text = File.ReadAllText(file.Path);

                if (text.Contains("BindingFlags.NonPublic", StringComparison.Ordinal) &&
                    !text.Contains("BindingFlags.Public", StringComparison.Ordinal))
                {
                    violations.Add($"{file.Path}: reflection against non-public members is prohibited in unit tests.");
                }

                if (text.Contains("GetMethod(", StringComparison.Ordinal) &&
                    text.Contains("NonPublic", StringComparison.Ordinal))
                {
                    violations.Add($"{file.Path}: GetMethod with NonPublic is prohibited in unit tests.");
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenNoCommentBannersAreUsed()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                string text = File.ReadAllText(file.Path);
                string[] lines = text.Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    string trimmed = lines[index].Trim();

                    if (trimmed.StartsWith("// --", StringComparison.Ordinal) ||
                        trimmed.StartsWith("// ====", StringComparison.Ordinal) ||
                        trimmed.StartsWith("// ***", StringComparison.Ordinal))
                    {
                        violations.Add($"{file.Path}:{index + 1}: Comment banners are prohibited; group tests by production method without banners.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenTestFixtures_WhenChecked_ThenFixtureNamesEndWithTestsAndAreNotGeneric()
        {
            string[] bannedExact = { "AdditionalApiTests", "ExtraTests", "MiscellaneousTests", "CommonApiTests" };
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                foreach (ClassDeclarationSyntax type in file.Descendants<ClassDeclarationSyntax>())
                {
                    string name = type.Identifier.ValueText;

                    if (type.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)) ||
                        !type.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
                    {
                        continue;
                    }

                    // Fixtures are classes carrying [TestFixture].
                    bool isFixture = type.AttributeLists
                        .SelectMany(list => list.Attributes)
                        .Any(attribute => attribute.Name.ToString().Contains("TestFixture", StringComparison.Ordinal));

                    if (!isFixture)
                    {
                        continue;
                    }

                    if (!name.EndsWith("Tests", StringComparison.Ordinal))
                    {
                        violations.Add(SourceLoader.Describe(file, type, $"Test fixture '{name}' must end with 'Tests'."));
                    }

                    if (bannedExact.Contains(name))
                    {
                        violations.Add(SourceLoader.Describe(file, type, $"Generic catch-all fixture name '{name}' is prohibited."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenTestFixtures_WhenChecked_ThenTestMethodsHaveAtMostSevenParameters()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    if (method.ParameterList.Parameters.Count > 7)
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Test method '{method.Identifier.ValueText}' declares more than 7 parameters."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenDummyImplementationsAreTopLevelInternalClasses()
        {
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                foreach (ClassDeclarationSyntax type in file.Descendants<ClassDeclarationSyntax>())
                {
                    bool isNested = type.Parent is TypeDeclarationSyntax;

                    if (isNested)
                    {
                        violations.Add(SourceLoader.Describe(file, type, $"Dummy implementation '{type.Identifier.ValueText}' must be a top-level internal class in a separate file, never nested."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenNoPlatformSpecificPathsOrConsoleAssumptions()
        {
            string[] bannedLiterals = { "C:\\", "/home/", "/Users/", "\\server\\" };
            List<string> violations = [];

            foreach (SourceFile file in TestFiles.Value)
            {
                string text = File.ReadAllText(file.Path);

                foreach (string literal in bannedLiterals)
                {
                    if (text.Contains(literal, StringComparison.Ordinal))
                    {
                        violations.Add($"{file.Path}: platform-specific path literal '{literal}' is prohibited; tests must be cross-platform.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenSolution_WhenChecked_ThenSolutionFileHasPrescribedShape()
        {
            string solutionPath = Path.Combine(
                Path.GetDirectoryName(ArchitecturePaths.ProductionSourceRoot) ?? string.Empty,
                "NuciDAL.slnx");

            Assert.That(File.Exists(solutionPath), Is.True, $"Solution file '{solutionPath}' must exist.");

            string text = File.ReadAllText(solutionPath).Trim();

            Assert.That(text.StartsWith("<Solution>", StringComparison.Ordinal), Is.True,
                "The .slnx file must start with <Solution> (no attributes).");
            Assert.That(text.EndsWith("</Solution>", StringComparison.Ordinal), Is.True,
                "The .slnx file must end with </Solution> (no attributes).");
            Assert.That(text.Contains("<?xml", StringComparison.Ordinal), Is.False,
                "The .slnx file must not contain an XML declaration.");
            Assert.That(text.Contains("<Version>", StringComparison.Ordinal), Is.False,
                "The .slnx file must not contain a <Version> element.");
        }

        [Test]
        public void GivenSolution_WhenChecked_ThenProjectsHaveOnlyPathAttributeAndPrescribedOrder()
        {
            string solutionPath = Path.Combine(
                Path.GetDirectoryName(ArchitecturePaths.ProductionSourceRoot) ?? string.Empty,
                "NuciDAL.slnx");

            XDocument solution = XDocument.Load(solutionPath);
            XElement[] projectElements = solution.Root!.Elements("Project").ToArray();

            Assert.That(projectElements, Is.Not.Empty);

            foreach (XElement project in projectElements)
            {
                Assert.That(project.Attributes().Select(a => a.Name.LocalName).ToArray(),
                    Is.EquivalentTo(new[] { "Path" }),
                    "Each <Project> element must carry only the Path attribute.");
            }

            string[] paths = projectElements
                .Select(project => project.Attribute("Path")?.Value ?? string.Empty)
                .ToArray();

            // Main project first, then test projects alphabetically.
            Assert.That(paths[0], Is.EqualTo("NuciDAL/NuciDAL.csproj"));
            string[] remaining = paths.Skip(1).ToArray();
            Assert.That(remaining, Is.EqualTo(remaining.OrderBy(path => path, StringComparer.Ordinal).ToArray()));
        }

        [Test]
        public void GivenTestProjects_WhenChecked_ThenIsTestProjectAndExcludeFromCodeCoverageAreDeclared()
        {
            foreach ((string projectPath, XDocument project) in LoadAllProjects().Where(pair => Path.GetFileName(pair.projectPath).Contains("Tests", StringComparison.Ordinal)))
            {
                string? isTestProject = project.Descendants("IsTestProject").SingleOrDefault()?.Value;
                string? exclude = project.Descendants("ExcludeFromCodeCoverage").SingleOrDefault()?.Value;

                Assert.That(isTestProject, Is.EqualTo("true"), $"{projectPath} must declare <IsTestProject>true</IsTestProject>.");
                Assert.That(exclude, Is.EqualTo("true"), $"{projectPath} must declare <ExcludeFromCodeCoverage>true</ExcludeFromCodeCoverage>.");
            }
        }

        private static IEnumerable<(string projectPath, XDocument project)> LoadAllProjects()
        {
            string root = Path.GetDirectoryName(ArchitecturePaths.ProductionSourceRoot) ?? string.Empty;

            foreach (string projectPath in Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories)
                .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj"))
                .OrderBy(file => file, StringComparer.Ordinal))
            {
                yield return (projectPath, XDocument.Load(projectPath));
            }
        }

        private static bool HasTestAttribute(MethodDeclarationSyntax method)
            => method.AttributeLists
                .SelectMany(list => list.Attributes)
                .Any(attribute =>
                {
                    string name = attribute.Name.ToString();
                    return name.Contains("Test", StringComparison.Ordinal) &&
                        !name.Contains("TestFixture", StringComparison.Ordinal);
                });

        private static bool HasTestCaseAttribute(MethodDeclarationSyntax method)
            => method.AttributeLists
                .SelectMany(list => list.Attributes)
                .Any(attribute => attribute.Name.ToString().Contains("TestCase", StringComparison.Ordinal));

    }
}
