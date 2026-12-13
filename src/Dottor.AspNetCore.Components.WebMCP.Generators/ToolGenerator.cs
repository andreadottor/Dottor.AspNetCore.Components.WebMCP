using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Dottor.AspNetCore.Components.WebMCP.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class ToolGenerator : IIncrementalGenerator
{
    private const string Runtime = "Dottor.AspNetCore.Components.WebMCP.";
    private const string Api = "global::" + Runtime;
    private const string Json = "global::System.Text.Json.";
    private const string Cancellation = "System.Threading.CancellationToken";
    private static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            Runtime + "WebMcpToolAttribute",
            static (node, _) => node is MethodDeclarationSyntax,
            static (item, token) =>
            {
                var method = (IMethodSymbol)item.TargetSymbol;
                var diagnostics = new List<Diagnostic>();
                var tool = Analyze(diagnostics.Add, token, method.ContainingType, method, item.Attributes[0]);
                return new Candidate(method, tool, diagnostics);
            })
            .WithComparer(CandidateComparer.Instance)
            .WithTrackingName("WebMcpAttributedMethods");

        context.RegisterSourceOutput(methods.Collect(), static (output, items) => Emit(output, items));
    }

    private static void Emit(SourceProductionContext output, ImmutableArray<Candidate> items)
    {
        foreach (var group in items.GroupBy(item => item.Method.ContainingType.ToDisplayString(), StringComparer.Ordinal))
        {
            output.CancellationToken.ThrowIfCancellationRequested();
            var component = group.First().Method.ContainingType;
            foreach (var diagnostic in group.SelectMany(item => item.Diagnostics))
                output.ReportDiagnostic(diagnostic);

            var tools = group.Where(item => item.Tool is not null).Select(item => item.Tool!)
                .OrderBy(tool => tool.Method.ToDisplayString(Qualified), StringComparer.Ordinal).ToArray();

            var duplicates = tools.GroupBy(tool => tool.Name, StringComparer.Ordinal)
                .Where(names => names.Count() > 1).Select(names => names.Key);

            foreach (var tool in tools.Where(tool => duplicates.Contains(tool.Name)))
                Report(output.ReportDiagnostic, "001", "Duplicate tool name", $"The tool name '{tool.Name}' must be unique within the component.", tool.Method);

            Write(output, component, tools.Where(tool => !duplicates.Contains(tool.Name)).ToArray());
        }
    }

    private static Tool? Analyze(Action<Diagnostic> report, System.Threading.CancellationToken token,
        INamedTypeSymbol component, IMethodSymbol method, AttributeData configuration)
    {
        if (component.ContainingType is not null || component.Arity != 0 || component.IsRecord ||
            component.TypeKind != TypeKind.Class ||
            !component.DeclaringSyntaxReferences.Any(reference =>
                reference.GetSyntax(token) is ClassDeclarationSyntax declaration &&
                declaration.Modifiers.Any(SyntaxKind.PartialKeyword)))
        {
            Report(report, "010", "Unsupported component declaration",
                "Declare WebMCP tools in a top-level, non-generic partial class.", method);
            return null;
        }

        if (!IsComponent(component))
        {
            Report(report, "006", "Component is not configured for WebMCP",
                "Declare the tool on a component derived from ComponentBase.", method);
            return null;
        }

        if (method.IsGenericMethod)
        {
            Report(report, "005", "Generic tool method", "Use a non-generic tool method.", method);
            return null;
        }

        if (method.IsStatic || method.IsAbstract || method.ReturnsByRef || method.ReturnsByRefReadonly ||
            (method.IsAsync && method.ReturnsVoid) || method.ExplicitInterfaceImplementations.Length > 0)
        {
            Report(report, "011", "Unsupported method configuration",
                "Use an instance method with a body and a regular return value. Use Task for async methods.", method);
            return null;
        }

        var name = configuration.ConstructorArguments[0].Value as string ?? SnakeCase(method.Name);
        if (name.Length is < 1 or > 128 || name.Any(ch => !IsNameCharacter(ch)))
        {
            Report(report, "009", "Invalid tool name", "Use 1–128 ASCII letters, digits, underscores, hyphens or periods.", method);
            return null;
        }

        var description = Description(method);
        if (string.IsNullOrWhiteSpace(description))
        {
            Report(report, "004", "Missing tool description", "Describe the tool with DescriptionAttribute.", method, DiagnosticSeverity.Warning);
            description = name;
        }

        string? availability = null;
        if (Text(configuration, "EnabledWhen") is string memberName)
        {
            availability = AvailabilityExpression(component, memberName);
            if (availability is null)
            {
                Report(report, "013", "Invalid tool availability member",
                    "EnabledWhen must name a readable instance bool property or a parameterless instance bool method declared on the component.", method);
                return null;
            }
        }

        var context = Attribute(component, Runtime + "WebMcpJsonContextAttribute")?
            .ConstructorArguments[0].Value as INamedTypeSymbol;
        var properties = new List<string>();
        var required = new List<string>();
        var arguments = new List<string>();
        var cancellationCount = 0;

        foreach (var parameter in method.Parameters)
        {
            if (parameter.RefKind != RefKind.None)
            {
                Report(report, "007", "By-reference parameter", "Pass tool arguments by value.", parameter);
                return null;
            }

            if (parameter.Type.ToDisplayString() == Cancellation)
            {
                if (++cancellationCount > 1)
                {
                    Report(report, "011", "Multiple cancellation tokens", "Declare at most one CancellationToken.", parameter);
                    return null;
                }

                arguments.Add("token");
                continue;
            }

            var shape = Schema(parameter.Type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), forInput: true);
            if (shape is null || parameter.IsOptional && !parameter.HasExplicitDefaultValue)
            {
                Report(report, "002", "Unsupported parameter type", $"The argument '{parameter.Name}' needs a supported, non-recursive JSON shape.", parameter);
                return null;
            }

            var metadata = Metadata(report, parameter.Type, context, parameter);
            if (metadata is null)
                return null;

            var typeName = TypeName(parameter.Type);
            var defaultValue = parameter.HasExplicitDefaultValue ? Constant(parameter.ExplicitDefaultValue) : null;
            if (parameter.HasExplicitDefaultValue && defaultValue is null)
            {
                Report(report, "012", "Unsupported parameter default", "Use a finite JSON-compatible default value.", parameter);
                return null;
            }

            properties.Add(Quote(parameter.Name) + ":" + Decorate(shape, Description(parameter), defaultValue));
            var missing = parameter.HasExplicitDefaultValue
                ? parameter.ExplicitDefaultValue is null ? "default!" :
                  "(" + typeName + ")" + Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatPrimitive(parameter.ExplicitDefaultValue, true, false) +
                  (parameter.ExplicitDefaultValue is decimal ? "m" : "")
                : Api + $"GeneratedToolJson.Missing<{typeName}>()";
            if (!parameter.HasExplicitDefaultValue)
                required.Add(Quote(parameter.Name));

            arguments.Add($"input.TryGetProperty({Literal(parameter.Name)}, out var argument{parameter.Ordinal}) ? " +
                $"{Api}GeneratedToolJson.Read(argument{parameter.Ordinal}, {metadata}, {Boolean(AcceptsNull(parameter.Type) || IsJsonElement(parameter.Type))}) : {missing}");
        }

        var returns = method.ReturnType;
        var asynchronous = returns is INamedTypeSymbol named && named.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks" &&
            named.Name is "Task" or "ValueTask";
        var hasResult = !method.ReturnsVoid && (!asynchronous || ((INamedTypeSymbol)returns).Arity == 1);
        var resultType = asynchronous && hasResult ? ((INamedTypeSymbol)returns).TypeArguments[0] : returns;
        string? resultMetadata = null;
        string? resultSchema = null;
        if (hasResult)
        {
            resultSchema = Schema(resultType, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));
            if (resultSchema is null)
            {
                Report(report, "003", "Unsupported result type", "Return a supported JSON type, Task or ValueTask.", method);
                return null;
            }

            resultMetadata = Metadata(report, resultType, context, method);
            if (resultMetadata is null)
                return null;
        }

        return new Tool(method, name, description!, ObjectSchema(properties, required), arguments,
            asynchronous, resultMetadata, Hint(configuration, "ReadOnlyHint"), Hint(configuration, "ConsequentialHint"), availability,
            Text(configuration, "Title"), Text(configuration, "OutputSchema") ?? resultSchema,
            Hint(configuration, "UntrustedContentHint"), Hint(configuration, "Debugging"));
    }

    private static void Write(SourceProductionContext output, INamedTypeSymbol component, Tool[] tools)
    {
        if (tools.Length == 0)
        {
            // Complete the marker contract even when diagnostics already prevent compilation.
            if (!component.AllInterfaces.Any(type => type.ToDisplayString() == Runtime + "IWebMcpComponent") ||
                component.ContainingType is not null || component.Arity != 0 || component.IsRecord ||
                !component.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is ClassDeclarationSyntax declaration &&
                    declaration.Modifiers.Any(SyntaxKind.PartialKeyword)))
                return;
        }

        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n");
        if (!component.ContainingNamespace.IsGlobalNamespace)
            source.Append("namespace ").Append(component.ContainingNamespace.ToDisplayString()).Append(";\n\n");

        source.Append("partial class @").Append(component.Name).Append(" : ").Append(Api).Append("IWebMcpComponent\n{\n");
        source.AppendLine($"    global::System.Collections.Generic.IReadOnlyList<{Api}WebMcpToolBinding> {Api}IWebMcpComponent.GetWebMcpTools() =>");
        source.AppendLine("    [");
        for (var index = 0; index < tools.Length; index++)
        {
            var initializer = tools[index].Availability is { } availability
                ? $" {{ IsAvailable = () => {availability} }}"
                : "";
            source.AppendLine($"        new(__webMcpDescriptor{index}, __ExecuteWebMcp{index}){initializer},");
        }
        source.AppendLine("    ];");

        for (var index = 0; index < tools.Length; index++)
        {
            var tool = tools[index];
            source.AppendLine();
            source.AppendLine($"    private static readonly {Api}WebMcpToolDescriptor __webMcpDescriptor{index} =");
            source.AppendLine($"        new({Literal(tool.Name)}, {Literal(tool.Description)}, {Literal(tool.Schema)}, {Boolean(tool.ReadOnly)}, {Boolean(tool.Consequential)})");
            source.AppendLine("        {");
            if (tool.Title is not null)
                source.AppendLine($"            Title = {Literal(tool.Title)},");
            if (tool.OutputSchema is not null)
                source.AppendLine($"            OutputSchema = {Literal(tool.OutputSchema)},");
            source.AppendLine($"            UntrustedContentHint = {Boolean(tool.UntrustedContent)}, Debugging = {Boolean(tool.Debugging)}");
            source.AppendLine("        };");
            source.AppendLine($"    private static readonly {Json}JsonElement __webMcpSchema{index} = {Api}GeneratedToolJson.ParseSchema(__webMcpDescriptor{index}.InputSchema);");
            source.AppendLine();
            source.AppendLine($"    private async global::System.Threading.Tasks.ValueTask<{Json}JsonElement> __ExecuteWebMcp{index}({Json}JsonElement input, global::System.Threading.CancellationToken token)");
            source.AppendLine("    {");
            source.AppendLine($"        {Api}GeneratedToolJson.Validate(input, __webMcpSchema{index});");
            source.AppendLine($"        {Json}JsonElement result = default;");
            source.AppendLine(tool.Asynchronous ? "        await InvokeAsync(async () =>" : "        await InvokeAsync(() =>");
            source.AppendLine("        {");
            source.AppendLine("            token.ThrowIfCancellationRequested();");
            source.AppendLine("            try");
            source.AppendLine("            {");
            var invocation = (tool.Asynchronous ? "await " : "") + $"this.@{tool.Method.Name}({string.Join(", ", tool.Arguments)})";
            if (tool.ResultMetadata is not null)
                source.AppendLine($"                result = {Json}JsonSerializer.SerializeToElement({invocation}, {tool.ResultMetadata});");
            else
            {
                source.AppendLine($"                {invocation};");
                source.AppendLine($"                result = {Api}GeneratedToolJson.Null;");
            }
            source.AppendLine("            }");
            source.AppendLine("            finally");
            source.AppendLine("            {");
            source.AppendLine("                if (!token.IsCancellationRequested)");
            source.AppendLine("                    StateHasChanged();");
            source.AppendLine("            }");
            source.AppendLine("        });");
            source.AppendLine("        return result;");
            source.AppendLine("    }");
        }

        source.AppendLine("}");
        output.AddSource(component.ToDisplayString().Replace('@', '_') + ".WebMcp.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }

    private static string? Metadata(Action<Diagnostic> report, ITypeSymbol type, INamedTypeSymbol? context, ISymbol location)
    {
        var typeName = TypeName(type);
        if (Scalar(type) is not null ||
            (type is INamedTypeSymbol nullable && nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && Scalar(nullable.TypeArguments[0]) is not null) ||
            IsJsonElement(type))
            return $"{Api}GeneratedToolJson.Scalar<{typeName}>()";

        if (context is not null && context.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonSerializableAttribute" &&
            SymbolEqualityComparer.Default.Equals(attribute.ConstructorArguments[0].Value as ITypeSymbol, type)))
        {
            var options = Attribute(context, "System.Text.Json.Serialization.JsonSourceGenerationOptionsAttribute");
            if (options is not null && (options.ConstructorArguments.Length > 0 || options.NamedArguments.Length > 0))
            {
                Report(report, "012", "Unsupported JSON context settings",
                    "Use a dedicated JSON source-generation context with the default serialization settings.", location);
                return null;
            }

            return $"{Api}GeneratedToolJson.Metadata<{typeName}>({TypeName(context)}.Default)";
        }

        Report(report, "008", "Missing serialization metadata",
            $"Add [JsonSerializable(typeof({type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString()}))] to a source-generated context and apply WebMcpJsonContext to the component.", location);
        return null;
    }

    private static string? Schema(ITypeSymbol type, HashSet<ITypeSymbol> stack, bool forInput = false)
    {
        if (!stack.Add(type))
            return null;
        try
        {
            if (type is INamedTypeSymbol nullable && nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            {
                var underlying = Schema(nullable.TypeArguments[0], stack, forInput);
                return underlying is null ? null : NullableSchema(underlying);
            }

            string? schema = Scalar(type);
            if (schema is null && IsJsonElement(type))
                return "{}";

            if (schema is null && type is INamedTypeSymbol enumeration && type.TypeKind == TypeKind.Enum)
            {
                if (Attribute(type, "System.FlagsAttribute") is not null ||
                    Attribute(type, "System.Text.Json.Serialization.JsonConverterAttribute") is not null)
                    return null;

                // System.Text.Json also writes numeric enum values without a declared name.
                if (!forInput && enumeration.EnumUnderlyingType is { } underlying)
                    return Scalar(underlying);

                var values = enumeration.GetMembers().OfType<IFieldSymbol>()
                    .Where(field => field.HasConstantValue).Select(field => Constant(field.ConstantValue)!).Distinct().ToArray();
                return values.Length == 0 ? null : "{\"type\":\"integer\",\"enum\":[" + string.Join(",", values) + "]}";
            }

            if (schema is null && type is IArrayTypeSymbol array)
            {
                if (array.Rank != 1)
                    return null;

                // System.Text.Json uses base64 for byte arrays.
                schema = array.ElementType.SpecialType == SpecialType.System_Byte
                    ? "{\"type\":\"string\"}" : ArraySchema(Schema(array.ElementType, stack, forInput));
            }
            else if (schema is null && type is INamedTypeSymbol collection &&
                collection.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>" or "System.Collections.Generic.IReadOnlyList<T>")
            {
                schema = ArraySchema(Schema(collection.TypeArguments[0], stack, forInput));
            }
            else if (schema is null && type is INamedTypeSymbol dto &&
                type.TypeKind is TypeKind.Class or TypeKind.Struct && dto.Arity == 0 &&
                type.SpecialType == SpecialType.None && !IsPlatformType(dto) &&
                (dto.BaseType?.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType) &&
                !dto.IsAbstract && !dto.IsRefLikeType && !HasUnsupportedJsonAttributes(dto))
            {
                var properties = new List<string>();
                var required = new List<string>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                var constructor = forInput ? InputConstructor(dto) : null;
                if (forInput && constructor is null)
                    return null;

                var boundParameters = 0;
                foreach (var member in dto.GetMembers().OrderBy(member => member.Name, StringComparer.Ordinal))
                {
                    if (member.DeclaredAccessibility != Accessibility.Public || member.IsStatic ||
                        member is not IPropertySymbol { IsIndexer: false, GetMethod.DeclaredAccessibility: Accessibility.Public } property)
                        continue;

                    var constructorBound = constructor?.Parameters.Any(parameter =>
                        StringComparer.OrdinalIgnoreCase.Equals(parameter.Name, property.Name) &&
                        SymbolEqualityComparer.Default.Equals(parameter.Type, property.Type)) == true;
                    if (constructorBound)
                        boundParameters++;

                    if (IsUnconditionallyIgnored(property))
                        continue;
                    if (constructor is not null && !constructorBound &&
                        property.SetMethod?.DeclaredAccessibility != Accessibility.Public)
                        return null;

                    var name = Attribute(property, "System.Text.Json.Serialization.JsonPropertyNameAttribute")?
                        .ConstructorArguments[0].Value as string ?? property.Name;
                    var shape = Schema(property.Type, stack, forInput);
                    if (shape is null || !names.Add(name) || HasUnsupportedJsonAttributes(property))
                        return null;

                    properties.Add(Quote(name) + ":" + Decorate(shape, Description(property), null));
                    if (!AcceptsNull(property.Type) || property.IsRequired ||
                        Attribute(property, "System.Text.Json.Serialization.JsonRequiredAttribute") is not null)
                        required.Add(Quote(name));
                }

                if (constructor is not null && boundParameters != constructor.Parameters.Length)
                    return null;
                schema = properties.Count == 0 ? null : ObjectSchema(properties, required);
            }

            return schema is not null && AcceptsNull(type) ? NullableSchema(schema) : schema;
        }
        finally
        {
            stack.Remove(type);
        }
    }

    private static IMethodSymbol? InputConstructor(INamedTypeSymbol type)
    {
        var annotated = type.InstanceConstructors.Where(constructor =>
            Attribute(constructor, "System.Text.Json.Serialization.JsonConstructorAttribute") is not null).ToArray();
        if (annotated.Length != 0)
            return annotated.Length == 1 ? annotated[0] : null;

        var visible = type.InstanceConstructors.Where(constructor =>
            constructor.DeclaredAccessibility == Accessibility.Public).ToArray();
        return visible.FirstOrDefault(constructor => constructor.Parameters.IsEmpty) ??
            (visible.Length == 1 ? visible[0] : null);
    }

    private static bool IsPlatformType(INamedTypeSymbol type)
    {
        var name = type.ContainingAssembly.Identity.Name;
        return name is "System" or "mscorlib" or "netstandard" ||
            name.StartsWith("System.", StringComparison.Ordinal);
    }

    private static bool IsUnconditionallyIgnored(IPropertySymbol property)
    {
        var ignore = Attribute(property, "System.Text.Json.Serialization.JsonIgnoreAttribute");
        if (ignore is null)
            return false;
        if (ignore.NamedArguments.Length == 0)
            return true;

        var condition = ignore.NamedArguments.FirstOrDefault(argument => argument.Key == "Condition").Value;
        return condition.Type is INamedTypeSymbol enumType &&
            enumType.GetMembers("Always").OfType<IFieldSymbol>()
                .Any(member => member.HasConstantValue && Equals(member.ConstantValue, condition.Value));
    }

    private static bool HasUnsupportedJsonAttributes(ISymbol symbol) => symbol.GetAttributes().Any(attribute =>
        attribute.AttributeClass is { } type && type.ContainingNamespace.ToDisplayString() == "System.Text.Json.Serialization" &&
        type.Name is not ("JsonPropertyNameAttribute" or "JsonRequiredAttribute" or "JsonConstructorAttribute"));

    private static string? Scalar(ITypeSymbol type)
    {
        var integer = type.SpecialType switch
        {
            SpecialType.System_Byte => IntegerSchema(byte.MinValue, byte.MaxValue),
            SpecialType.System_SByte => IntegerSchema(sbyte.MinValue, sbyte.MaxValue),
            SpecialType.System_Int16 => IntegerSchema(short.MinValue, short.MaxValue),
            SpecialType.System_UInt16 => IntegerSchema(ushort.MinValue, ushort.MaxValue),
            SpecialType.System_Int32 => IntegerSchema(int.MinValue, int.MaxValue),
            SpecialType.System_UInt32 => IntegerSchema(uint.MinValue, uint.MaxValue),
            SpecialType.System_Int64 => IntegerSchema(long.MinValue, long.MaxValue),
            SpecialType.System_UInt64 => IntegerSchema(ulong.MinValue, ulong.MaxValue),
            _ => null
        };
        if (integer is not null)
            return integer;

        var kind = type.SpecialType switch
        {
            SpecialType.System_String => "{\"type\":\"string\"}",
            SpecialType.System_Boolean => "{\"type\":\"boolean\"}",
            SpecialType.System_Single => "{\"type\":\"number\",\"format\":\"float\"}",
            SpecialType.System_Double => "{\"type\":\"number\",\"format\":\"double\"}",
            SpecialType.System_Decimal => "{\"type\":\"number\",\"format\":\"decimal\"}",
            _ => null
        };
        if (kind is not null)
            return kind;

        var format = type.ToDisplayString() switch
        {
            "System.Guid" => "uuid",
            "System.DateTime" or "System.DateTimeOffset" => "date-time",
            "System.DateOnly" => "date",
            "System.TimeOnly" => "time",
            _ => null
        };
        return format is null ? null : "{\"type\":\"string\",\"format\":" + Quote(format) + "}";
    }

    private static string IntegerSchema(decimal minimum, decimal maximum) =>
        "{\"type\":\"integer\",\"minimum\":" + Constant(minimum) + ",\"maximum\":" + Constant(maximum) + "}";

    private static string ObjectSchema(IEnumerable<string> properties, IEnumerable<string> required) =>
        "{\"type\":\"object\",\"properties\":{" + string.Join(",", properties) +
        "},\"required\":[" + string.Join(",", required) + "],\"additionalProperties\":false}";

    private static string NullableSchema(string schema) => "{\"anyOf\":[" + schema + ",{\"type\":\"null\"}]}";
    private static string? ArraySchema(string? items) => items is null ? null : "{\"type\":\"array\",\"items\":" + items + "}";
    private static string Decorate(string schema, string? description, string? defaultValue)
    {
        var parts = new List<string>();
        if (schema.Length > 2)
            parts.Add(schema.Substring(1, schema.Length - 2));
        if (description is not null)
            parts.Add("\"description\":" + Quote(description));
        if (defaultValue is not null)
            parts.Add("\"default\":" + defaultValue);
        return "{" + string.Join(",", parts) + "}";
    }

    private static string? Constant(object? value) => value switch
    {
        null => "null",
        string text => Quote(text),
        bool flag => Boolean(flag),
        double number when double.IsInfinity(number) || double.IsNaN(number) => null,
        float number when float.IsInfinity(number) || float.IsNaN(number) => null,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => null
    };

    private static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        foreach (var ch in value)
        {
            if (ch is '"' or '\\')
                result.Append('\\').Append(ch);
            else if (ch < 32 || char.IsSurrogate(ch))
                result.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
            else
                result.Append(ch);
        }

        return result.Append('"').ToString();
    }

    private static string? AvailabilityExpression(INamedTypeSymbol component, string memberName)
    {
        foreach (var member in component.GetMembers(memberName))
        {
            if (member.IsStatic || !member.CanBeReferencedByName)
                continue;

            if (member is IPropertySymbol { GetMethod: not null, IsIndexer: false } property &&
                property.Type.SpecialType == SpecialType.System_Boolean)
                return "this.@" + memberName;

            if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary, Arity: 0, Parameters.Length: 0 } method &&
                method.ReturnType.SpecialType == SpecialType.System_Boolean)
                return "this.@" + memberName + "()";
        }

        return null;
    }

    private static bool IsComponent(INamedTypeSymbol component)
    {
        for (var current = component.BaseType; current is not null; current = current.BaseType)
            if (current.ToDisplayString() == "Microsoft.AspNetCore.Components.ComponentBase")
                return true;
        return false;
    }

    private static string SnakeCase(string value)
    {
        var name = new StringBuilder();
        for (var index = 0; index < value.Length; index++)
        {
            var ch = value[index];
            if (index > 0 && char.IsUpper(ch) && value[index - 1] != '_' &&
                (char.IsLower(value[index - 1]) || char.IsDigit(value[index - 1]) ||
                 (index + 1 < value.Length && char.IsLower(value[index + 1]))))
                name.Append('_');
            name.Append(char.ToLowerInvariant(ch));
        }
        return name.ToString();
    }

    private static bool IsNameCharacter(char ch) =>
        ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '.';
    private static string? Text(AttributeData attribute, string key) =>
        attribute.NamedArguments.FirstOrDefault(pair => pair.Key == key).Value.Value as string;
    private static bool Hint(AttributeData attribute, string key) =>
        attribute.NamedArguments.Any(pair => pair.Key == key && pair.Value.Value is true);
    private static bool IsJsonElement(ITypeSymbol type) => type.ToDisplayString() == "System.Text.Json.JsonElement";
    private static bool AcceptsNull(ITypeSymbol type) => type.NullableAnnotation == NullableAnnotation.Annotated ||
        type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
    private static string TypeName(ITypeSymbol type) => type.ToDisplayString(Qualified);
    private static string Boolean(bool value) => value ? "true" : "false";
    private static string Literal(string value) => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(value, true);
    private static AttributeData? Attribute(ISymbol symbol, string name) =>
        symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == name);
    private static string? Description(ISymbol symbol) =>
        Attribute(symbol, "System.ComponentModel.DescriptionAttribute")?.ConstructorArguments[0].Value as string;

    private static void Report(Action<Diagnostic> report, string id, string title, string message,
        ISymbol location, DiagnosticSeverity severity = DiagnosticSeverity.Error)
    {
        var descriptor = new DiagnosticDescriptor("WMCP" + id, title, "{0}", "WebMCP", severity, true);
        report(Diagnostic.Create(descriptor, location.Locations.FirstOrDefault(), message));
    }

    private sealed class Candidate(IMethodSymbol method, Tool? tool, List<Diagnostic> diagnostics)
    {
        internal IMethodSymbol Method { get; } = method;
        internal Tool? Tool { get; } = tool;
        internal IReadOnlyList<Diagnostic> Diagnostics { get; } = diagnostics;
    }

    private sealed class CandidateComparer : IEqualityComparer<Candidate>
    {
        internal static CandidateComparer Instance { get; } = new();

        public bool Equals(Candidate? left, Candidate? right)
        {
            if (ReferenceEquals(left, right))
                return true;
            if (left is null || right is null ||
                left.Method.ToDisplayString(Qualified) != right.Method.ToDisplayString(Qualified) ||
                !Equals(left.Method.Locations.FirstOrDefault(), right.Method.Locations.FirstOrDefault()) ||
                !left.Diagnostics.Select(DiagnosticKey).SequenceEqual(right.Diagnostics.Select(DiagnosticKey)))
                return false;

            var first = left.Tool;
            var second = right.Tool;
            if (first is null || second is null)
                return first is null && second is null;

            return first.Name == second.Name && first.Description == second.Description && first.Schema == second.Schema &&
                first.Asynchronous == second.Asynchronous && first.ResultMetadata == second.ResultMetadata &&
                first.ReadOnly == second.ReadOnly && first.Consequential == second.Consequential &&
                first.Availability == second.Availability && first.Title == second.Title &&
                first.OutputSchema == second.OutputSchema && first.UntrustedContent == second.UntrustedContent &&
                first.Debugging == second.Debugging &&
                first.Arguments.SequenceEqual(second.Arguments);
        }

        public int GetHashCode(Candidate value) => StringComparer.Ordinal.GetHashCode(value.Method.ToDisplayString(Qualified));

        private static (string Id, string Message, Location Location) DiagnosticKey(Diagnostic diagnostic) =>
            (diagnostic.Id, diagnostic.GetMessage(CultureInfo.InvariantCulture), diagnostic.Location);
    }

    private sealed class Tool(IMethodSymbol method, string name, string description, string schema, List<string> arguments,
        bool asynchronous, string? resultMetadata, bool readOnly, bool consequential, string? availability,
        string? title, string? outputSchema, bool untrustedContent, bool debugging)
    {
        internal IMethodSymbol Method { get; } = method;
        internal string Name { get; } = name;
        internal string Description { get; } = description;
        internal string Schema { get; } = schema;
        internal List<string> Arguments { get; } = arguments;
        internal bool Asynchronous { get; } = asynchronous;
        internal string? ResultMetadata { get; } = resultMetadata;
        internal bool ReadOnly { get; } = readOnly;
        internal bool Consequential { get; } = consequential;
        internal string? Availability { get; } = availability;
        internal string? Title { get; } = title;
        internal string? OutputSchema { get; } = outputSchema;
        internal bool UntrustedContent { get; } = untrustedContent;
        internal bool Debugging { get; } = debugging;
    }
}
