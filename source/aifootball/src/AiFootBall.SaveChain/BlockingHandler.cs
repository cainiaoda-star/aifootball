namespace AiFootBall.SaveChain;

/// <summary>任何出站请求都失败。验收进程不能靠“应该不会调用”放过外网。</summary>
public sealed class BlockingHandler : HttpMessageHandler
{
    public int Attempts { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Attempts++;
        throw new InvalidOperationException(
            "SaveChain 阻断了外网请求：" + request.Method + " " + request.RequestUri);
    }
}
