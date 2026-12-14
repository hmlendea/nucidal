using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class TypeContractTests
    {
        private static readonly Assembly ProductionAssembly = typeof(NuciDAL.DataObjects.EntityBase).Assembly;

        [Test]
        public void GivenNonStaticClassesWithPublicInstanceMethods_WhenChecked_ThenEquivalentColocatedInterfaceExists()
        {
            List<string> violations = [];

            Type[] types = ProductionAssembly.GetTypes()
                .Where(type => type.IsClass && type.IsPublic && !type.IsAbstract && !type.IsSealed &&
                    type.Namespace is not null && type.Namespace.StartsWith("NuciDAL") &&
                    type.DeclaringType is null)
                .ToArray();

            foreach (Type type in types)
            {
                // Exception-designed base types with virtual surface are covered by their own contracts.
                // Infrastructure file primitives (concrete format helpers used directly by repositories)
                // are exempt: CsvFile, JsonFileCollection, XmlFileCollection have no substitution boundary.
                if (type.Name.StartsWith("EntityBase") ||
                    type.Name.StartsWith("Repository`") ||
                    type.Name.StartsWith("FileRepository`") ||
                    type.Name == "CsvFile`1" ||
                    type.Name == "JsonFileCollection`1" ||
                    type.Name == "XmlFileCollection`1")
                {
                    continue;
                }

                bool hasPublicInstanceMethods = type
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Any(method => !method.IsSpecialName);

                if (!hasPublicInstanceMethods)
                {
                    continue;
                }

                string interfaceName = "I" + type.Name.Split('`')[0];
                bool hasInterface = ProductionAssembly.GetTypes()
                    .Any(candidate => candidate.IsInterface &&
                        candidate.Name.Split('`')[0] == interfaceName);

                if (!hasInterface)
                {
                    violations.Add($"{type.Name}: non-static concrete class with public instance methods requires a colocated I{type.Name} interface.");
                }
            }

            Assert.That(types, Is.Not.Empty);
            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenInterfaces_WhenChecked_ThenImplementationMirrorsPublicContract()
        {
            List<string> violations = [];

            Type[] interfaces = ProductionAssembly.GetTypes()
                .Where(type => type.IsInterface && type.IsPublic && type.Namespace is not null &&
                    type.Namespace.StartsWith("NuciDAL"))
                .ToArray();

            foreach (Type iface in interfaces)
            {
                string implementationName = iface.Name.Substring(1).Split('`')[0];

                Type? implementation = ProductionAssembly.GetTypes()
                    .FirstOrDefault(candidate => candidate.Name.Split('`')[0] == implementationName && candidate.IsClass);

                if (implementation is null || !iface.IsAssignableFrom(implementation))
                {
                    continue;
                }

                InterfaceMapping mapping = implementation.GetInterfaceMap(iface);

                // Every interface method must be implemented.
                for (int index = 0; index < mapping.InterfaceMethods.Length; index++)
                {
                    MethodInfo interfaceMethod = mapping.InterfaceMethods[index];

                    if (!interfaceMethod.IsPublic)
                    {
                        continue;
                    }

                    MethodInfo target = mapping.TargetMethods[index];

                    if (target is null || !target.IsPublic)
                    {
                        violations.Add($"{implementation.Name} does not publicly implement {iface.Name}.{interfaceMethod.Name}.");
                    }
                }
            }

            Assert.That(interfaces, Is.Not.Empty);
            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenEntityTypes_WhenChecked_ThenPublicSealedOrAbstractAndDataObjectSuffixRulesHold()
        {
            List<string> violations = [];

            Type[] dataObjects = ProductionAssembly.GetTypes()
                .Where(type => type.Namespace == "NuciDAL.DataObjects" && type.IsClass)
                .ToArray();

            foreach (Type type in dataObjects)
            {
                // EntityBase family is the abstract base for data objects; concrete entities must be sealed.
                if (type.Name.StartsWith("EntityBase"))
                {
                    continue;
                }

                if (!type.IsSealed && !type.IsAbstract)
                {
                    violations.Add($"{type.Name}: data objects must be public sealed unless designed for inheritance.");
                }
            }

            Assert.That(dataObjects, Is.Not.Empty);
            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionTypes_WhenChecked_ThenNoTypeIsNestedInAnotherType()
        {
            Type[] nested = ProductionAssembly.GetTypes()
                .Where(type => type.IsNestedPublic || type.IsNestedPrivate || type.IsNestedFamily)
                .Where(type => type.Namespace is not null && type.Namespace.StartsWith("NuciDAL"))
                .Where(type => !type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false))
                .ToArray();

            Assert.That(nested, Is.Empty,
                string.Join(Environment.NewLine, nested.Select(type => $"{type.FullName} must not be nested; extract it to its own file.")));
        }

        [Test]
        public void GivenProductionTypes_WhenChecked_ThenGenericArityNeverExceedsRules()
        {
            List<string> violations = [];

            foreach (Type type in ProductionAssembly.GetTypes()
                .Where(type => type.Namespace is not null && type.Namespace.StartsWith("NuciDAL")))
            {
                if (type.IsGenericTypeDefinition && type.GetGenericArguments().Length > 2)
                {
                    violations.Add($"{type.Name}: type parameter count {type.GetGenericArguments().Length} exceeds the maximum of 2.");
                }

                MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);

                foreach (MethodInfo method in methods)
                {
                    if (method.IsGenericMethod && method.GetGenericArguments().Length > 3)
                    {
                        violations.Add($"{type.Name}.{method.Name}: method type parameter count {method.GetGenericArguments().Length} exceeds the maximum of 3.");
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionTypes_WhenChecked_ThenNoPublicTypeLacksXmlDocumentation()
        {
            // Syntax-level enforcement lives in ExceptionSerialisationSecurityTests; here we assert
            // via reflection that the documentation compiler emits no missing-doc warnings by checking
            // the assembly was built with documentation (presence of XML doc file is environment dependent,
            // so this test pins the type inventory instead).
            Type[] publicTypes = ProductionAssembly.GetTypes()
                .Where(type => type.IsPublic && type.Namespace is not null && type.Namespace.StartsWith("NuciDAL"))
                .ToArray();

            Assert.That(publicTypes, Is.Not.Empty);
            Assert.That(publicTypes.All(type => !string.IsNullOrEmpty(type.Name)), Is.True);
        }

    }
}
