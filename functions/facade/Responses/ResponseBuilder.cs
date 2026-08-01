using System.Text.Json.Nodes;
using Facade.Options;
using Integration.Abstractions.Expressions;
using Microsoft.AspNetCore.Http;

namespace Facade.Responses;

/// <summary>Renders a <see cref="ResponseCase"/> — status, headers and body are all
/// expression templates evaluated against the same <see cref="ExpressionContext"/> used for
/// CloudEvent mapping, so <c>$ce.id</c> in a response body reflects the event the caller will
/// actually see downstream.</summary>
public static class ResponseBuilder
{
    public static IResult Build(HttpRequest request, ResponseCase responseCase, ExpressionContext context, IExpressionEvaluator evaluator, string? detail = null)
    {
        foreach (var (key, template) in responseCase.Headers)
        {
            request.HttpContext.Response.Headers[key] = evaluator.EvaluateTemplate(template, context);
        }

        var body = responseCase.Body is null ? null : EvaluateTree(responseCase.Body, context, evaluator);

        if (responseCase.ProblemDetails)
        {
            var problem = body as JsonObject ?? new JsonObject();
            problem["status"] ??= responseCase.Status;
            if (detail is not null)
            {
                problem["detail"] = detail;
            }

            return Results.Json(problem, statusCode: responseCase.Status, contentType: "application/problem+json");
        }

        return body is null ? Results.StatusCode(responseCase.Status) : Results.Json(body, statusCode: responseCase.Status);
    }

    private static JsonNode? EvaluateTree(JsonNode node, ExpressionContext context, IExpressionEvaluator evaluator)
    {
        switch (node)
        {
            case JsonObject obj:
                var newObj = new JsonObject();
                foreach (var (key, value) in obj)
                {
                    newObj[key] = value is null ? null : EvaluateTree(value, context, evaluator);
                }

                return newObj;

            case JsonArray arr:
                var newArr = new JsonArray();
                foreach (var item in arr)
                {
                    newArr.Add(item is null ? null : EvaluateTree(item, context, evaluator));
                }

                return newArr;

            case JsonValue v when v.TryGetValue<string>(out var s):
                return evaluator.EvaluateAsNode(s, context);

            default:
                return node.DeepClone();
        }
    }
}
