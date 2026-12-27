using WorkLedger.Core;

namespace WorkLedger.Api.Controllers;

internal static class JsonRequestValidator
{
    public static bool IsValid(string json) => JsonSchemaValidator.IsValidJson(json);
}
