namespace Grubbling.Llm;

// The part of an OpenAI-style model list that Grubbling reads. Ollama's /v1 address answers in the same shape.
public sealed record ModelListReply(List<ModelListItem>? Data);

public sealed record ModelListItem(string? Id);
