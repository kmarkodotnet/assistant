namespace FamilyOs.Infrastructure.Ai.Options;

/// <summary>
/// 07-llm-melyebb-integracio C4 — vision-model fallback for photographed documents. Default OFF
/// ("csak erős-gép profilon engedélyezett"); ADR-0019 chose <c>qwen3-vl:30b</c> as the model
/// (already present locally, no separate pull needed).
/// </summary>
public sealed class VisionOptions
{
    public const string Section = "Ai:Vision";

    public bool Enabled { get; set; }

    public string Model { get; set; } = "qwen3-vl:30b";

    /// <summary>OCR confidence (0-1, TesseractOcrExtractor's own scale) below which the vision
    /// fallback is tried. A null OCR confidence (Tesseract failed entirely) also counts as
    /// "below threshold" — see CompositeDocumentTextExtractor.</summary>
    public decimal ConfidenceThreshold { get; set; } = 0.6m;
}
