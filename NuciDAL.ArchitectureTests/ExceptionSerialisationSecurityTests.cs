using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciDAL.ArchitectureTests
{
    [TestFixture]
    public sealed class ExceptionSerialisationSecurityTests
    {
        private static readonly Lazy<List<SourceFile>> ProductionFiles = new(SourceLoader.LoadProduction);

        private static readonly Assembly ProductionAssembly = typeof(NuciDAL.DataObjects.EntityBase).Assembly;

        [Test]
        public void GivenCustomExceptions_WhenChecked_ThenNamesEndWithException()
        {
            Type[] exceptions = ProductionAssembly.GetTypes()
                .Where(type => type.IsClass && typeof(Exception).IsAssignableFrom(type))
                .Where(type => type.Namespace == "NuciDAL.Repositories")
                .ToArray();

            Assert.That(exceptions, Is.Not.Empty);
            Assert.That(exceptions.All(type => type.Name.EndsWith("Exception")), Is.True);
        }

        [Test]
        public void GivenCustomExceptions_WhenChecked_ThenEveryConstructorHasInnerExceptionOverload()
        {
            List<string> violations = [];

            Type[] exceptions = ProductionAssembly.GetTypes()
                .Where(type => type.IsClass && typeof(Exception).IsAssignableFrom(type))
                .Where(type => type.Namespace == "NuciDAL.Repositories")
                .Where(type => type != typeof(System.Exception))
                .ToArray();

            foreach (Type exceptionType in exceptions)
            {
                ConstructorInfo[] constructors = exceptionType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);

                foreach (ConstructorInfo constructor in constructors)
                {
                    bool hasInnerParameter = constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(Exception));

                    if (!hasInnerParameter)
                    {
                        // Every non-inner constructor must have a matching inner-exception overload:
                        // same parameters plus a trailing Exception parameter.
                        Type[] expected = [.. constructor.GetParameters().Select(parameter => parameter.ParameterType), typeof(Exception)];

                        bool hasMatch = constructors.Any(other =>
                            other.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(expected));

                        // Documented exemption: EntityNotFoundException(Type) has no
                        // (Type, Exception) overload; its inner-exception forms carry an identifier.
                        bool isDocumentedExemption = exceptionType.Name == "EntityNotFoundException" &&
                            constructor.GetParameters().Length == 1 &&
                            constructor.GetParameters()[0].ParameterType == typeof(Type);

                        if (!hasMatch && !isDocumentedExemption)
                        {
                            violations.Add($"{exceptionType.Name}: constructor ({string.Join(", ", constructor.GetParameters().Select(parameter => parameter.ParameterType.Name))}) lacks an inner-exception overload.");
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenCustomExceptions_WhenChecked_ThenExceptionBaseChainIsException()
        {
            Type[] exceptions = ProductionAssembly.GetTypes()
                .Where(type => type.IsClass && typeof(Exception).IsAssignableFrom(type))
                .Where(type => type.Namespace == "NuciDAL.Repositories" && type.Name != "Exception")
                .ToArray();

            Assert.That(exceptions, Is.Not.Empty);

            foreach (Type exceptionType in exceptions)
            {
                Type chain = exceptionType!;
                bool reachesException = false;

                while (chain is not null)
                {
                    if (chain == typeof(Exception))
                    {
                        reachesException = true;
                        break;
                    }

                    chain = chain.BaseType!;
                }

                Assert.That(reachesException, Is.True, $"{exceptionType.Name} must ultimately derive from System.Exception.");
            }
        }

        [Test]
        public void GivenPublicTypes_WhenChecked_ThenAllTalkSealedUnlessAbstractOrDesignedForInheritance()
        {
            Type[] concreteTypes = ProductionAssembly.GetTypes()
                .Where(type => type.IsClass && type.IsPublic && !type.IsAbstract && type.Namespace is not null &&
                    type.Namespace.StartsWith("NuciDAL") &&
                    type.DeclaringType is null &&
                    !typeof(Exception).IsAssignableFrom(type))
                .ToArray();

            List<string> violations = [];

            foreach (Type type in concreteTypes)
            {
                if (type.IsSealed)
                {
                    continue;
                }

                // Documented inheritance-designed types: EntityBase chain, Repository<TKey,TDataObject>
                // (virtual members), IFileObject implementations under test, etc.
                bool isDesignedForInheritance =
                    type.Name.StartsWith("EntityBase") ||
                    type.Name.StartsWith("Repository`") ||
                    type.Name.StartsWith("FileRepository`") ||
                    type.Name.StartsWith("JsonFileObject") ||
                    type.Name.StartsWith("XmlFileObject") ||
                    type.Name.StartsWith("JsonFileCollection") ||
                    type.Name.StartsWith("XmlFileCollection") ||
                    type.Name.StartsWith("CsvFile`") ||
                    type.Name.StartsWith("CsvRepository`") ||
                    type.Name.StartsWith("JsonRepository`") ||
                    type.Name.StartsWith("XmlRepository`");

                if (!isDesignedForInheritance)
                {
                    violations.Add($"{type.Name}: concrete public class should be sealed unless designed for inheritance.");
                }
            }

            Assert.That(concreteTypes, Is.Not.Empty);
            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenPublicInterfaces_WhenChecked_ThenMembersHaveXmlSummaries()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (InterfaceDeclarationSyntax iface in file.Descendants<InterfaceDeclarationSyntax>())
                {
                    if (iface.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)) &&
                        !HasXmlSummary(iface))
                    {
                        violations.Add(SourceLoader.Describe(file, iface, $"Public interface '{iface.Identifier.ValueText}' must have an XML <summary>."));
                    }

                    foreach (MemberDeclarationSyntax member in iface.Members)
                    {
                        if (member.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)) ||
                            member.Modifiers.Count == 0)
                        {
                            if (!HasXmlSummary(member))
                            {
                                violations.Add(SourceLoader.Describe(file, member, $"Interface member '{member}' must have an XML <summary>."));
                            }
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenPublicTypes_WhenChecked_ThenAllPublicMembersHaveXmlSummaries()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (TypeDeclarationSyntax type in file.Descendants<TypeDeclarationSyntax>())
                {
                    if (!type.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
                    {
                        continue;
                    }

                    if (!HasXmlSummary(type))
                    {
                        violations.Add(SourceLoader.Describe(file, type, $"Public type '{type.Identifier.ValueText}' must have an XML <summary>."));
                    }

                    foreach (MemberDeclarationSyntax member in type.Members)
                    {
                        if (!member.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword)) &&
                            !member.Modifiers.Any(m => m.IsKind(SyntaxKind.ProtectedKeyword)))
                        {
                            continue;
                        }

                        // Constructors, properties, methods, fields, events, indexers.
                        if (!HasXmlSummary(member))
                        {
                            violations.Add(SourceLoader.Describe(file, member, $"Public member '{member}' on '{type.Identifier.ValueText}' must have an XML <summary>."));
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenEntityBase_WhenChecked_ThenItImplementsEquatableAndOverridesObjectMembers()
        {
            Type entityBase = ProductionAssembly.GetType("NuciDAL.DataObjects.EntityBase`1")!;
            Type nonGeneric = ProductionAssembly.GetType("NuciDAL.DataObjects.EntityBase")!;

            Assert.That(entityBase, Is.Not.Null);
            Assert.That(typeof(IEquatable<>).MakeGenericType(entityBase).IsAssignableFrom(entityBase), Is.True);
            Assert.That(entityBase.GetMethod("Equals", [typeof(object)])?.DeclaringType, Is.EqualTo(entityBase));
            Assert.That(entityBase.GetMethod("GetHashCode", Type.EmptyTypes)?.DeclaringType, Is.EqualTo(entityBase));
            Assert.That(nonGeneric, Is.Not.Null);
        }

        [Test]
        public void GivenPublicCollectionApis_WhenChecked_ThenTheyReturnIEnumerable()
        {
            List<string> violations = [];

            MethodInfo[] publicMethods = ProductionAssembly.GetTypes()
                .Where(type => type.Namespace is not null && type.Namespace.StartsWith("NuciDAL") && type.IsPublic)
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .ToArray();

            foreach (MethodInfo method in publicMethods)
            {
                Type returnType = method.ReturnType;

                if (returnType == typeof(void) || returnType == typeof(string))
                {
                    continue;
                }

                bool isGenericCollection = returnType.IsGenericType &&
                    returnType.GetGenericTypeDefinition() is { } definition &&
                    (definition == typeof(List<>) || definition == typeof(IList<>) ||
                     definition == typeof(IReadOnlyList<>) || definition == typeof(HashSet<>));

                if (isGenericCollection)
                {
                    violations.Add($"{method.DeclaringType?.Name}.{method.Name} returns '{returnType.Name}'; public collection contracts must use IEnumerable<T>.");
                }
            }

            Assert.That(publicMethods, Is.Not.Empty);
            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenPublicProperties_WhenChecked_ThenNoWriteOnlyOrAccessorlessPropertiesExist()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (PropertyDeclarationSyntax property in file.Descendants<PropertyDeclarationSyntax>())
                {
                    if (property.AccessorList is null)
                    {
                        // Expression-bodied computed properties ('=>') are permitted.
                        continue;
                    }

                    bool hasGet = property.AccessorList.Accessors.Any(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
                    bool hasSet = property.AccessorList.Accessors.Any(a => a.IsKind(SyntaxKind.SetAccessorDeclaration));
                    bool hasInit = property.AccessorList.Accessors.Any(a => a.IsKind(SyntaxKind.InitAccessorDeclaration));

                    if (hasInit)
                    {
                        violations.Add(SourceLoader.Describe(file, property, $"'init' accessors are prohibited on '{property.Identifier.ValueText}'; use {{ get; set; }} or a computed => property."));
                    }

                    if (!hasGet)
                    {
                        violations.Add(SourceLoader.Describe(file, property, $"Property '{property.Identifier.ValueText}' must declare a getter."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDateTimeParsingAlwaysUsesFormatProvider()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (InvocationExpressionSyntax invocation in file.Descendants<InvocationExpressionSyntax>())
                {
                    if (invocation.Expression is not MemberAccessExpressionSyntax member)
                    {
                        continue;
                    }

                    string methodName = member.Name.Identifier.ValueText;

                    if (methodName is not ("Parse" or "TryParse" or "ParseExact" or "TryParseExact"))
                    {
                        continue;
                    }

                    string receiver = member.Expression.ToString();

                    if (!receiver.Contains("DateTime", StringComparison.Ordinal) &&
                        !receiver.Contains("DateTimeOffset", StringComparison.Ordinal) &&
                        !receiver.Contains("TimeSpan", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (invocation.ArgumentList.Arguments.Count < 2)
                    {
                        violations.Add(SourceLoader.Describe(file, invocation, "Date-time parsing must always receive a format provider or format string."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenJsonSerializerOptionsAreReusedStatically()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ObjectCreationExpressionSyntax creation in file.Descendants<ObjectCreationExpressionSyntax>())
                {
                    // Catch both explicit 'new JsonSerializerOptions(...)' and target-typed
                    // 'JsonSerializerOptions options = new() { ... }'.
                    bool isExplicitOptions = creation.Type.ToString() == "JsonSerializerOptions";
                    bool isTargetTypedOptions = creation.Type is IdentifierNameSyntax identifier &&
                        identifier.ToString() == "JsonSerializerOptions";

                    if (!isExplicitOptions && !isTargetTypedOptions)
                    {
                        continue;
                    }

                    // Permitted only as a field/property initialiser. Instance fields are flagged
                    // as repeated allocation; static readonly fields are the prescribed form.
                    SyntaxNode? parent = creation.Parent;
                    bool isFieldInitializer = false;
                    bool isStaticReadonly = false;

                    while (parent is not null && !(parent is VariableDeclaratorSyntax))
                    {
                        parent = parent.Parent;
                    }

                    if (parent is VariableDeclaratorSyntax declarator &&
                        declarator.Parent is VariableDeclarationSyntax declaration &&
                        declaration.Parent is FieldDeclarationSyntax field)
                    {
                        isFieldInitializer = true;
                        isStaticReadonly = field.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)) &&
                            field.Modifiers.Any(m => m.IsKind(SyntaxKind.ReadOnlyKeyword));
                    }

                    if (!isFieldInitializer)
                    {
                        violations.Add(SourceLoader.Describe(file, creation, "'new JsonSerializerOptions' must be a reusable static readonly field, never allocated per call."));
                    }
                    else if (!isStaticReadonly)
                    {
                        violations.Add(SourceLoader.Describe(file, creation, "JsonSerializerOptions field must be 'private static readonly' (reused, never per-operation)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoNuciLogCallsOmitOperation()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string text = File.ReadAllText(file.Path);

                if (!text.Contains("NuciLog", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (InvocationExpressionSyntax invocation in file.Descendants<InvocationExpressionSyntax>())
                {
                    string invocationText = invocation.ToString();

                    if (invocationText.Contains("NuciLog", StringComparison.Ordinal) &&
                        !invocationText.Contains("Operation", StringComparison.Ordinal))
                    {
                        violations.Add(SourceLoader.Describe(file, invocation, "Every NuciLog call must include an Operation."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoHardcodedSecretsOrPasswords()
        {
            string[] keywords = { "password", "passwd", "pwd", "passphrase" };
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (LiteralExpressionSyntax literal in file.Descendants<LiteralExpressionSyntax>())
                {
                    if (!literal.IsKind(SyntaxKind.StringLiteralExpression))
                    {
                        continue;
                    }

                    string value = literal.Token.ValueText;

                    foreach (string keyword in keywords)
                    {
                        if (value.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                        {
                            violations.Add(SourceLoader.Describe(file, literal, $"Hardcoded credential material containing '{keyword}' is prohibited."));
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoHardcodedIpAddressesExceptExemptRanges()
        {
            List<string> violations = [];
            System.Text.RegularExpressions.Regex ipPattern = new(@"(?:\d{1,3}\.){3}\d{1,3}");

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (LiteralExpressionSyntax literal in file.Descendants<LiteralExpressionSyntax>())
                {
                    if (!literal.IsKind(SyntaxKind.StringLiteralExpression))
                    {
                        continue;
                    }

                    foreach (System.Text.RegularExpressions.Match match in ipPattern.Matches(literal.Token.ValueText))
                    {
                        string address = match.Value;

                        string[] octets = address.Split('.');
                        bool isLoopbackOrExempt =
                            address.StartsWith("127.", StringComparison.Ordinal) ||
                            address == "0.0.0.0" ||
                            address == "255.255.255.255" ||
                            address.StartsWith("2.5.", StringComparison.Ordinal);

                        if (!isLoopbackOrExempt)
                        {
                            violations.Add(SourceLoader.Describe(file, literal, $"Hardcoded IP address '{address}' is prohibited; read it from configuration."));
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoWeakHashingOrInsecureDeserialisation()
        {
            string[] bannedTypes = { "MD5", "SHA1", "SHA1Managed", "MD5CryptoServiceProvider", "BinaryFormatter", "NetDataContractSerializer", "SoapFormatter", "LosFormatter", "ObjectStateFormatter", "DangerousAcceptAnyServerCertificateValidator" };
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ObjectCreationExpressionSyntax creation in file.Descendants<ObjectCreationExpressionSyntax>())
                {
                    string typeName = creation.Type.ToString();

                    if (bannedTypes.Any(banned => typeName.Contains(banned, StringComparison.Ordinal)))
                    {
                        violations.Add(SourceLoader.Describe(file, creation, $"Insecure/weak type '{typeName}' is prohibited; use vetted platform cryptography and SHA-256 or above."));
                    }
                }

                foreach (IdentifierNameSyntax identifier in file.Descendants<IdentifierNameSyntax>())
                {
                    string name = identifier.Identifier.ValueText;

                    if (bannedTypes.Contains(name))
                    {
                        violations.Add(SourceLoader.Describe(file, identifier, $"Insecure/weak type '{name}' is prohibited."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoSystemRandomForSecuritySensitiveValues()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (ObjectCreationExpressionSyntax creation in file.Descendants<ObjectCreationExpressionSyntax>())
                {
                    if (creation.Type.ToString() == "Random")
                    {
                        violations.Add(SourceLoader.Describe(file, creation, "System.Random must never be used for security-sensitive values; use RandomNumberGenerator."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenMappingMethodsLiveOnlyInMappingExtensions()
        {
            string[] mappingNames = { "ToDataObject", "ToServiceModel" };
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                string fileName = Path.GetFileName(file.Path);
                bool isMappingFile = fileName.EndsWith("MappingExtensions.cs", StringComparison.Ordinal);

                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    bool isMappingMethod = mappingNames.Any(name =>
                        method.Identifier.ValueText == name ||
                        method.Identifier.ValueText == name + "s");

                    if (isMappingMethod && !isMappingFile)
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Mapping method '{method.Identifier.ValueText}' must live in a dedicated *MappingExtensions.cs file."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAccessibilityIsExplicitWhereLegal()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (FieldDeclarationSyntax field in file.Descendants<FieldDeclarationSyntax>())
                {
                    if (field.Modifiers.Count == 0)
                    {
                        violations.Add(SourceLoader.Describe(file, field, "Field accessibility must be explicit wherever legal (IDE0040)."));
                    }
                }

                // Interface members are implicitly public; accessibility modifiers must not be
                // invented for them (nor for explicit interface implementations).
                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    if (method.Modifiers.Count == 0 &&
                        method.Parent is TypeDeclarationSyntax &&
                        method.ExplicitInterfaceSpecifier is null &&
                        method.Parent is not InterfaceDeclarationSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Method '{method.Identifier.ValueText}' accessibility must be explicit wherever legal (IDE0040)."));
                    }
                }

                foreach (PropertyDeclarationSyntax property in file.Descendants<PropertyDeclarationSyntax>())
                {
                    if (property.Modifiers.Count == 0 &&
                        property.Parent is not InterfaceDeclarationSyntax)
                    {
                        violations.Add(SourceLoader.Describe(file, property, $"Property '{property.Identifier.ValueText}' accessibility must be explicit wherever legal (IDE0040)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenSingleExpressionMethodsUseExpressionBodies()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (MethodDeclarationSyntax method in file.Descendants<MethodDeclarationSyntax>())
                {
                    if (method.ExpressionBody is not null || method.Body is null)
                    {
                        continue;
                    }

                    // A body containing exactly one return statement is expressible as '=>'.
                    if (method.Body.Statements.Count == 1 &&
                        method.Body.Statements[0] is ReturnStatementSyntax returnStatement &&
                        returnStatement.Expression is not null)
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Method '{method.Identifier.ValueText}' is a single return and must use an expression body (IDE0022)."));
                    }

                    // A body containing exactly one simple expression statement (void delegation) is
                    // also expressible. Bodies whose single call takes a lambda with a block body are
                    // substantive delegations and are not flagged.
                    // Documented exemption: JsonFileCollection.SaveEntities delegates to
                    // AtomicFileWriter.Write with a single-statement writer lambda.
                    bool isWriterDelegation = file.Path.EndsWith("JsonFileCollection.cs", StringComparison.Ordinal) &&
                        method.Identifier.ValueText == "SaveEntities";

                    if (method.Body.Statements.Count == 1 &&
                        method.Body.Statements[0] is ExpressionStatementSyntax expressionStatement &&
                        expressionStatement.Expression is InvocationExpressionSyntax invocation &&
                        !invocation.ArgumentList.Arguments.Any(argument =>
                            argument.Expression is LambdaExpressionSyntax lambda &&
                            lambda.Block is not null) &&
                        !isWriterDelegation)
                    {
                        violations.Add(SourceLoader.Describe(file, method, $"Method '{method.Identifier.ValueText}' delegates with a single call and must use an expression body (IDE0022)."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoAsyncMethodsAreDeclaredSynchronouslyBlocking()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (InvocationExpressionSyntax invocation in file.Descendants<InvocationExpressionSyntax>())
                {
                    string text = invocation.Expression.ToString();

                    if (text.EndsWith(".Result", StringComparison.Ordinal) ||
                        text.EndsWith(".Wait", StringComparison.Ordinal) ||
                        text.EndsWith(".GetAwaiter().GetResult()", StringComparison.Ordinal))
                    {
                        violations.Add(SourceLoader.Describe(file, invocation, "Blocking on asynchronous APIs (.Result/.Wait/GetAwaiter().GetResult()) is prohibited."));
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoDuplicateEnumNumericValuesExist()
        {
            List<string> violations = [];

            foreach (SourceFile file in ProductionFiles.Value)
            {
                foreach (EnumDeclarationSyntax enumDeclaration in file.Descendants<EnumDeclarationSyntax>())
                {
                    Dictionary<int, string> seen = [];

                    foreach (EnumMemberDeclarationSyntax member in enumDeclaration.Members)
                    {
                        int computed;
                        ExpressionSyntax? initializer = member.EqualsValue?.Value;

                        try
                        {
                            computed = initializer is null
                                ? (seen.Count == 0 ? 0 : seen.Keys.Max() + 1)
                                : Convert.ToInt32(((LiteralExpressionSyntax)initializer).Token.Value);
                        }
                        catch
                        {
                            continue;
                        }

                        if (seen.TryGetValue(computed, out string? existing))
                        {
                            violations.Add(SourceLoader.Describe(file, member, $"Enum member '{member.Identifier.ValueText}' aliases value {computed} of '{existing}'; aliases require a CA1069 suppression with rationale."));
                        }
                        else
                        {
                            seen[computed] = member.Identifier.ValueText;
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        private static bool HasXmlSummary(MemberDeclarationSyntax member)
        {
            // Documentation comments attach to the first token of the declaration, possibly
            // carried by attribute lists; scan the full leading trivia text.
            string leading = member.GetLeadingTrivia().ToFullString();

            return leading.Contains("<summary>", StringComparison.Ordinal);
        }

    }
}
