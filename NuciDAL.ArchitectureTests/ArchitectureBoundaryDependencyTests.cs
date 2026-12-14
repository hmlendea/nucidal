using System;
using System.Linq;
using System.Reflection;

using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.NUnit;

using NUnit.Framework;

using NuciDAL.DataObjects;
using NuciDAL.IO;
using NuciDAL.Repositories;

using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class ArchitectureBoundaryDependencyTests
    {
        private static readonly global::System.Reflection.Assembly ProductionAssembly = typeof(EntityBase).Assembly;

        private static readonly Architecture Architecture = new ArchLoader()
            .LoadAssemblies(ProductionAssembly)
            .Build();

        private static readonly IObjectProvider<IType> DataObjectTypes = Types()
            .That().ResideInNamespace("NuciDAL.DataObjects");

        private static readonly IObjectProvider<IType> IoTypes = Types()
            .That().ResideInNamespace("NuciDAL.IO");

        private static readonly IObjectProvider<IType> RepositoryTypes = Types()
            .That().ResideInNamespace("NuciDAL.Repositories");

        [Test] public void GivenDataObjects_WhenChecked_ThenTheyDoNotDependOnRepositories()
            => Types().That().Are(DataObjectTypes).Should().NotDependOnAny(RepositoryTypes)
                .As("data objects must not depend on repositories").Check(Architecture);

        [Test] public void GivenIoTypes_WhenChecked_ThenTheyDoNotDependOnRepositories()
            => Types().That().Are(IoTypes).Should().NotDependOnAny(RepositoryTypes)
                .As("I/O types must not depend on repositories").Check(Architecture);

        [Test] public void GivenIoTypes_WhenChecked_ThenTheyDoNotDependOnDependencyInjection()
            => Types().That().Are(IoTypes).Should().NotDependOnAny(
                Types().That().ResideInNamespace("NuciDAL.DependencyInjection"))
                .As("I/O types must not depend on the dependency-injection layer")
                .Check(Architecture);

        [Test] public void GivenRepositoryTypes_WhenChecked_ThenTheyDependOnDataObjects()
            => Classes().That().Are(RepositoryTypes).And().HaveNameContaining("Repository")
                .Should().DependOnAny(DataObjectTypes)
                .As("repositories must depend on entity data objects").Check(Architecture);

        [Test] public void GivenLayers_WhenChecked_ThenDataObjectsDoNotDependOnRepositories()
            => Types().That().ResideInNamespace("NuciDAL.DataObjects").Should()
                .NotDependOnAny(Types().That().ResideInNamespace("NuciDAL.Repositories"))
                .As("data-objects layer must not depend on repositories").Check(Architecture);

        [Test] public void GivenLoadedArchitecture_WhenChecked_ThenEverySelectorReturnsAtLeastOneType()
        {
            Assert.That(DataObjectTypes.GetObjects(Architecture), Is.Not.Empty);
            Assert.That(IoTypes.GetObjects(Architecture), Is.Not.Empty);
            Assert.That(RepositoryTypes.GetObjects(Architecture), Is.Not.Empty);
        }

        [Test] public void GivenLoadedArchitecture_WhenChecked_ThenAllExpectedTypeNamesExist()
        {
            System.Type[] types = ProductionAssembly.GetTypes()
                .Where(type => type.Namespace is not null && type.Namespace.StartsWith("NuciDAL"))
                .OrderBy(type => type.FullName).ToArray();

            Assert.That(types.Length, Is.GreaterThan(20));
            Assert.That(types.Any(type => type.IsGenericType && type.Name == "Repository`2"), Is.True);
            Assert.That(types.Any(type => type.IsGenericType && type.Name == "JsonFileCollection`1"), Is.True);
            Assert.That(types.Any(type => type.IsInterface && type.Name == "IRepository`2"), Is.True);
            Assert.That(types.Any(type => type.IsInterface && type.Name == "IFileRepository`2"), Is.True);
        }
    }
}
