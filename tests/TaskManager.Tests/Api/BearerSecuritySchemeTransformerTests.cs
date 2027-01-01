using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using TaskManager.Api.Infrastructure;

namespace TaskManager.Tests.Api;

public sealed class BearerSecuritySchemeTransformerTests
{
    [Fact]
    public async Task Adds_a_jwt_bearer_scheme_required_by_the_whole_document()
    {
        var document = new OpenApiDocument();
        var context = new OpenApiDocumentTransformerContext
        {
            DocumentName = "v1",
            DescriptionGroups = [],
            ApplicationServices = new ServiceCollection().BuildServiceProvider(),
        };

        await new BearerSecuritySchemeTransformer().TransformAsync(document, context, CancellationToken.None);

        var scheme = Assert.IsType<OpenApiSecurityScheme>(document.Components?.SecuritySchemes?["Bearer"]);
        Assert.Equal(SecuritySchemeType.Http, scheme.Type);
        Assert.Equal("bearer", scheme.Scheme);
        Assert.Equal("JWT", scheme.BearerFormat);

        var requirement = Assert.Single(document.Security!);
        Assert.Equal("Bearer", Assert.Single(requirement.Keys).Reference.Id);
    }
}
