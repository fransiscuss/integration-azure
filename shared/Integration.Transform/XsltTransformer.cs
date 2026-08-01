using System.Xml;
using System.Xml.Xsl;

namespace Integration.Transform;

/// <summary>XML → XML/text via a compiled XSLT. The stylesheet path is read from
/// <see cref="TransformContext.Properties"/>["xsltPath"] and resolved relative to the
/// connector's config container, so a new mapping is a new blob, not a redeploy.</summary>
public sealed class XsltTransformer : ITransformer
{
    public string Name => "Xslt";

    public Task TransformAsync(Stream input, Stream output, TransformContext context, CancellationToken ct)
    {
        if (!context.Properties.TryGetValue("xsltContent", out var xsltContent))
        {
            throw new InvalidOperationException("Xslt transformer requires 'xsltContent' in transform settings");
        }

        var transform = new XslCompiledTransform();
        using (var stylesheetReader = XmlReader.Create(new StringReader(xsltContent)))
        {
            transform.Load(stylesheetReader);
        }

        using var inputReader = XmlReader.Create(input);
        using var writer = XmlWriter.Create(output, transform.OutputSettings);
        transform.Transform(inputReader, writer);
        return Task.CompletedTask;
    }
}
