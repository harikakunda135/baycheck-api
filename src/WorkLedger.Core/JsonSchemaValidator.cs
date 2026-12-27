using System.Text.Json;

namespace WorkLedger.Core;

public static class JsonSchemaValidator
{
    public static bool IsValidJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static IReadOnlyList<string> Validate(string payloadJson, string schemaJson)
    {
        using var payloadDocument = JsonDocument.Parse(payloadJson);
        using var schemaDocument = JsonDocument.Parse(schemaJson);
        var errors = new List<string>();

        if (schemaDocument.RootElement.TryGetProperty("properties", out var properties)
            && properties.ValueKind == JsonValueKind.Object)
        {
            ValidateObject(payloadDocument.RootElement, schemaDocument.RootElement, properties, errors);
        }

        return errors;
    }

    private static void ValidateObject(
        JsonElement payload,
        JsonElement schema,
        JsonElement properties,
        List<string> errors)
    {
        if (payload.ValueKind != JsonValueKind.Object)
        {
            errors.Add("Payload must be a JSON object.");
            return;
        }

        if (schema.TryGetProperty("required", out var required)
            && required.ValueKind == JsonValueKind.Array)
        {
            foreach (var field in required.EnumerateArray())
            {
                var name = field.GetString();
                if (!string.IsNullOrWhiteSpace(name)
                    && (!payload.TryGetProperty(name, out var value)
                        || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                        || (value.ValueKind == JsonValueKind.String
                            && string.IsNullOrWhiteSpace(value.GetString()))))
                {
                    errors.Add($"Field '{name}' is required.");
                }
            }
        }

        foreach (var property in properties.EnumerateObject())
        {
            if (!payload.TryGetProperty(property.Name, out var value)
                || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                continue;
            }

            ValidateProperty(property.Name, value, property.Value, errors);
        }
    }

    private static void ValidateProperty(
        string name,
        JsonElement value,
        JsonElement schema,
        List<string> errors)
    {
        var expectedType = schema.TryGetProperty("type", out var typeElement)
            ? typeElement.GetString()
            : "string";

        var validType = expectedType switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "number" or "integer" => value.ValueKind == JsonValueKind.Number,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "array" => value.ValueKind == JsonValueKind.Array,
            _ => true
        };

        if (!validType)
        {
            errors.Add($"Field '{name}' must be a {expectedType}.");
            return;
        }

        if (expectedType is "number" or "integer")
        {
            var number = value.GetDouble();
            if (expectedType == "integer" && number % 1 != 0)
                errors.Add($"Field '{name}' must be an integer.");
            if (schema.TryGetProperty("minimum", out var minimum)
                && minimum.TryGetDouble(out var minimumValue)
                && number < minimumValue)
                errors.Add($"Field '{name}' must be at least {minimumValue}.");
            if (schema.TryGetProperty("maximum", out var maximum)
                && maximum.TryGetDouble(out var maximumValue)
                && number > maximumValue)
                errors.Add($"Field '{name}' must be at most {maximumValue}.");
        }

        if (expectedType == "string")
        {
            var text = value.GetString() ?? string.Empty;
            if (schema.TryGetProperty("minLength", out var minimumLength)
                && minimumLength.TryGetInt32(out var minimumCharacters)
                && text.Length < minimumCharacters)
                errors.Add($"Field '{name}' must contain at least {minimumCharacters} characters.");
            if (schema.TryGetProperty("maxLength", out var maximumLength)
                && maximumLength.TryGetInt32(out var maximumCharacters)
                && text.Length > maximumCharacters)
                errors.Add($"Field '{name}' must contain no more than {maximumCharacters} characters.");

            if (schema.TryGetProperty("format", out var format)
                && format.GetString() == "email"
                && !text.Contains('@'))
                errors.Add($"Field '{name}' must be a valid email address.");
            if (schema.TryGetProperty("format", out format)
                && format.GetString() == "date"
                && !DateOnly.TryParse(text, out _))
                errors.Add($"Field '{name}' must be a valid date.");
        }

        if (schema.TryGetProperty("enum", out var options)
            && options.ValueKind == JsonValueKind.Array
            && !options.EnumerateArray().Any(option => option.ToString() == value.ToString()))
        {
            errors.Add($"Field '{name}' contains an unsupported value.");
        }

        if (expectedType == "array"
            && schema.TryGetProperty("minItems", out var minimumItems)
            && minimumItems.TryGetInt32(out var minimumItemCount)
            && value.GetArrayLength() < minimumItemCount)
        {
            errors.Add($"Field '{name}' must contain at least {minimumItemCount} item(s).");
        }
    }
}
