using System.Diagnostics;
using Integration.Abstractions;
using Integration.Abstractions.Expressions;

namespace Transformation.Processing;

/// <summary>Evaluates config templates (<c>output.pathTemplate</c>, <c>inputs[]</c>) against
/// the envelope metadata using the shared expression language.</summary>
public sealed class EnvelopeTemplateRenderer(IExpressionEvaluator evaluator)
{
    public string Render(string template, PipelineEnvelope envelope)
    {
        var context = new ExpressionContext
        {
            Body = EnvelopeMetadata.Build(envelope),
            TraceId = Activity.Current?.TraceId.ToString() ?? string.Empty,
            RequestId = envelope.EventId,
            Now = DateTimeOffset.UtcNow,
        };

        return evaluator.EvaluateTemplate(template, context);
    }
}
