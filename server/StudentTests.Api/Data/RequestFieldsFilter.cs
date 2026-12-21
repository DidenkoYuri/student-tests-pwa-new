using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace StudentTests.Api.Data;

public sealed class RequestFieldsFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (!context.Type.Name.EndsWith("Request")) return;
        var constructor = context.Type.GetConstructors().FirstOrDefault();
        if (constructor == null) return;
        var nullability = new System.Reflection.NullabilityInfoContext();
        foreach (var parameter in constructor.GetParameters())
        {
            if (parameter.HasDefaultValue || nullability.Create(parameter).ReadState != System.Reflection.NullabilityState.NotNull) continue;
            var name = schema.Properties.Keys.FirstOrDefault(key => string.Equals(key, parameter.Name, StringComparison.OrdinalIgnoreCase));
            if (name != null) schema.Required.Add(name);
        }
    }
}
