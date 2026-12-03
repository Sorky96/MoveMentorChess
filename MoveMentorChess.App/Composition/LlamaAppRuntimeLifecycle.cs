using MoveMentorChess.Analysis;

namespace MoveMentorChess.App.Composition;

internal sealed class LlamaAppRuntimeLifecycle : IAppRuntimeLifecycle
{
    public void ShutdownLlamaServer() => LlamaCppServerManager.Instance.Shutdown();
}
