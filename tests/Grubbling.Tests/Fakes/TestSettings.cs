using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

public static class TestSettings
{
    public static GrubblingSettings For(string dataDirectory)
    {
        return new GrubblingSettings
        {
            HomeAssistantUrl = "http://ha.test:8123",
            HomeAssistantToken = "test-token",
            DataDirectory = dataDirectory,
            LlmBaseUrl = "http://llm.test/v1",
            LlmApiKey = "llm-test-key",
            LlmModel = "test-model"
        };
    }
}
