using WorkLedger.Core;

namespace WorkLedger.Tests;

public class JsonSchemaValidatorTests
{
    private const string TimesheetSchema =
        """
        {
          "type":"object",
          "properties":{
            "employeeName":{"type":"string","minLength":1},
            "weekEnding":{"type":"string","format":"date"},
            "project":{"type":"string","enum":["Northwind modernization","Atlas platform"]},
            "totalHours":{"type":"number","minimum":1,"maximum":80},
            "notes":{"type":"string"}
          },
          "required":["employeeName","weekEnding","project","totalHours"]
        }
        """;

    [Fact]
    public void ValidTimesheetPassesValidation()
    {
        var payload =
            """
            {
              "employeeName":"Maya Thompson",
              "weekEnding":"2026-12-25",
              "project":"Northwind modernization",
              "totalHours":40
            }
            """;

        Assert.Empty(JsonSchemaValidator.Validate(payload, TimesheetSchema));
    }

    [Fact]
    public void InvalidTimesheetReportsActionableErrors()
    {
        var payload =
            """
            {
              "employeeName":"",
              "weekEnding":"not-a-date",
              "project":"Unknown project",
              "totalHours":90
            }
            """;

        var errors = JsonSchemaValidator.Validate(payload, TimesheetSchema);

        Assert.Contains("Field 'employeeName' is required.", errors);
        Assert.Contains("Field 'weekEnding' must be a valid date.", errors);
        Assert.Contains("Field 'project' contains an unsupported value.", errors);
        Assert.Contains("Field 'totalHours' must be at most 80.", errors);
    }

    [Fact]
    public void LegacyFieldSchemasRemainCompatible()
    {
        var legacySchema = """{"fields":[{"name":"businessPurpose","type":"textarea"}]}""";

        Assert.Empty(JsonSchemaValidator.Validate("""{"businessPurpose":"Client visit"}""", legacySchema));
    }
}
