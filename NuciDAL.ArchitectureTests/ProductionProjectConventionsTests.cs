using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class ProductionProjectConventionsTests
    {
        private static readonly string ProductionProjectPath = Path.Combine(
            ArchitecturePaths.ProductionSourceRoot, "NuciDAL.csproj");

        [Test]
        public void GivenProductionProject_WhenTargetFrameworkIsChecked_ThenItTargetsNet10()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string targetFramework = project.Descendants("TargetFramework").Single().Value;

            Assert.That(targetFramework, Is.EqualTo("net10.0"));
        }

        [Test]
        public void GivenProductionProject_WhenImplicitUsingsIsChecked_ThenItIsDisabled()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string implicitUsings = project.Descendants("ImplicitUsings").SingleOrDefault()?.Value ?? "disable";

            Assert.That(implicitUsings, Is.EqualTo("disable"));
        }

        [Test]
        public void GivenProductionProject_WhenLangVersionIsChecked_ThenItIsLatest()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string langVersion = project.Descendants("LangVersion").SingleOrDefault()?.Value ?? "latest";

            Assert.That(langVersion, Is.EqualTo("latest"));
        }

        [Test]
        public void GivenProductionProject_WhenNullableIsChecked_ThenItIsEnabled()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string nullable = project.Descendants("Nullable").SingleOrDefault()?.Value ?? "disable";

            Assert.That(nullable, Is.EqualTo("enable"));
        }

        [Test]
        public void GivenProductionProject_WhenIsPackableIsChecked_ThenItIsPackable()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string isPackable = project.Descendants("IsPackable").SingleOrDefault()?.Value ?? "false";

            Assert.That(isPackable, Is.EqualTo("true"));
        }

        [Test]
        public void GivenProductionProject_WhenPackageReferencesAreChecked_ThenTheyAreAlphabetical()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string[] packages = project.Descendants("PackageReference")
                .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
                .ToArray();

            Assert.That(packages, Is.Not.Empty);
            Assert.That(packages, Is.EqualTo(packages.OrderBy(package => package, StringComparer.Ordinal).ToArray()));
        }

        [Test]
        public void GivenProductionProject_WhenPackageReferencesAreChecked_ThenNoDuplicateIncludes()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string[] packages = project.Descendants("PackageReference")
                .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
                .ToArray();

            Assert.That(packages.Length, Is.EqualTo(packages.Distinct().Count()));
        }

        [Test]
        public void GivenProductionProject_WhenInternalsVisibleToIsChecked_ThenOnlyTestAssembliesAreVisible()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            var internalsVisibleTo = project.Descendants("AssemblyAttribute")
                .Where(attribute => attribute.Attribute("Include")?.Value ==
                    "System.Runtime.CompilerServices.InternalsVisibleTo")
                .Select(attribute => attribute.Element("_Parameter1")?.Value ?? string.Empty)
                .ToArray();

            Assert.That(internalsVisibleTo, Is.EquivalentTo(new[] { "NuciDAL.UnitTests", "NuciDAL.IntegrationTests" }));
        }

        [Test]
        public void GivenProductionProject_WhenProjectReferenceIsChecked_ThenNoTestProjectReference()
        {
            XDocument project = XDocument.Load(ProductionProjectPath);
            string[] references = project.Descendants("ProjectReference")
                .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
                .ToArray();

            Assert.That(references, Has.None.Contains("Tests"));
        }
    }
}
