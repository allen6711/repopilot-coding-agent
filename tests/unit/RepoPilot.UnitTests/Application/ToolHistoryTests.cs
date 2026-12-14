using System.Text.Json;
using RepoPilot.Application.Ports;
using RepoPilot.Infrastructure.Providers;

namespace RepoPilot.UnitTests.Application;

public sealed class ToolHistoryTests
{
    [Fact]
    public void SdkMessagesPreserveParallelCallsAndResults()
    {
        var assistant = new ChatMessage(ChatRole.Assistant, "Inspect both files.")
        {
            Calls =
            [
                new("a", "read_file", """{"path":"a.cs"}"""),
                new("b", "read_file", """{"path":"b.cs"}"""),
            ],
        };
        var user = new ChatMessage(ChatRole.User, "")
        {
            Replies = [new("a", "first"), new("b", "second")],
        };
        var request = JsonSerializer.SerializeToElement(AnthropicChatAdapter.ToSdkMessage(assistant));
        var result = JsonSerializer.SerializeToElement(AnthropicChatAdapter.ToSdkMessage(user));
        Assert.Equal("assistant", request.GetProperty("role").GetString());
        Assert.Equal("user", result.GetProperty("role").GetString());
        Assert.Equal("text", request.GetProperty("content")[0].GetProperty("type").GetString());
        for (var i = 0; i < 2; i++)
        {
            var call = request.GetProperty("content")[i + 1];
            var reply = result.GetProperty("content")[i];
            Assert.Equal("tool_use", call.GetProperty("type").GetString());
            Assert.Equal("tool_result", reply.GetProperty("type").GetString());
            Assert.Equal(assistant.Calls[i].Id, call.GetProperty("id").GetString());
            Assert.Equal(assistant.Calls[i].Id, reply.GetProperty("tool_use_id").GetString());
            Assert.Equal(assistant.Calls[i].Id + ".cs", call.GetProperty("input").GetProperty("path").GetString());
            Assert.Equal(user.Replies[i].Content, reply.GetProperty("content").GetString());
        }
    }
}
