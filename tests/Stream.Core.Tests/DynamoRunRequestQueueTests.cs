using Stream.Core.Execution;
using Xunit;

namespace Stream.Core.Tests;

public sealed class DynamoRunRequestQueueTests
{
    [Fact]
    public void EnqueueAndTryDequeue_IsFifo()
    {
        DynamoRunRequestQueue.Clear();
        try
        {
            var first = new DynamoRunRequest(@"C:\scripts\a.dyn", "A", "run-1");
            var second = new DynamoRunRequest(@"C:\scripts\b.dyn", "B", "run-2");
            DynamoRunRequestQueue.Enqueue(first);
            DynamoRunRequestQueue.Enqueue(second);
            Assert.Equal(2, DynamoRunRequestQueue.Count);

            Assert.True(DynamoRunRequestQueue.TryDequeue(out DynamoRunRequest? gotFirst));
            Assert.Equal(first, gotFirst);
            Assert.True(DynamoRunRequestQueue.TryDequeue(out DynamoRunRequest? gotSecond));
            Assert.Equal(second, gotSecond);
            Assert.False(DynamoRunRequestQueue.TryDequeue(out _));
            Assert.Equal(0, DynamoRunRequestQueue.Count);
        }
        finally
        {
            DynamoRunRequestQueue.Clear();
        }
    }

    [Fact]
    public void Clear_DiscardsPendingRequests()
    {
        DynamoRunRequestQueue.Clear();
        try
        {
            DynamoRunRequestQueue.Enqueue(new DynamoRunRequest(@"C:\scripts\a.dyn", "A", "run-1"));
            DynamoRunRequestQueue.Clear();
            Assert.Equal(0, DynamoRunRequestQueue.Count);
            Assert.False(DynamoRunRequestQueue.TryDequeue(out _));
        }
        finally
        {
            DynamoRunRequestQueue.Clear();
        }
    }
}
