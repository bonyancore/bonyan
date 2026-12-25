using Construction.Kernel.Users;
using Xunit;

namespace Construction.Kernel.Tests.Users;

public sealed class AsyncLocalUserContextTests
{
    [Fact]
    public void DefaultState_IsUnauthenticated_WithNullUserId()
    {
        var context = new AsyncLocalUserContext();

        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void BeginScope_WithValidActorId_SetsAndRestoresOnDispose()
    {
        var context = new AsyncLocalUserContext();
        var actorId = Ids.New();

        using (context.BeginScope(actorId))
        {
            Assert.True(context.IsAuthenticated);
            Assert.Equal(actorId, context.UserId);
        }

        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void BeginScope_NestedScopes_RestoreOuterActorOnInnerDispose()
    {
        var context = new AsyncLocalUserContext();
        var outerActor = Ids.New();
        var innerActor = Ids.New();

        using (context.BeginScope(outerActor))
        {
            Assert.Equal(outerActor, context.UserId);

            using (context.BeginScope(innerActor))
            {
                Assert.True(context.IsAuthenticated);
                Assert.Equal(innerActor, context.UserId);
            }

            Assert.True(context.IsAuthenticated);
            Assert.Equal(outerActor, context.UserId);
        }

        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void BeginSystemScope_ClearsOuterActorAndRestoresOnDispose()
    {
        var context = new AsyncLocalUserContext();
        var outerActor = Ids.New();

        using (context.BeginScope(outerActor))
        {
            Assert.True(context.IsAuthenticated);
            Assert.Equal(outerActor, context.UserId);

            using (context.BeginSystemScope())
            {
                Assert.False(context.IsAuthenticated);
                Assert.Null(context.UserId);
            }

            Assert.True(context.IsAuthenticated);
            Assert.Equal(outerActor, context.UserId);
        }

        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void BeginScope_WithGuidEmpty_ThrowsArgumentExceptionWithoutMutatingState()
    {
        var context = new AsyncLocalUserContext();
        var outerActor = Ids.New();

        using (context.BeginScope(outerActor))
        {
            Assert.Throws<ArgumentException>(() => context.BeginScope(Guid.Empty));
            Assert.True(context.IsAuthenticated);
            Assert.Equal(outerActor, context.UserId);
        }

        Assert.Throws<ArgumentException>(() => context.BeginScope(Guid.Empty));
        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var context = new AsyncLocalUserContext();
        var actorA = Ids.New();
        var actorB = Ids.New();

        var scopeA = context.BeginScope(actorA);
        scopeA.Dispose();

        using (context.BeginScope(actorB))
        {
            // Disposing scopeA a second time must not overwrite scopeB.
            scopeA.Dispose();
            Assert.Equal(actorB, context.UserId);
        }

        Assert.Null(context.UserId);
    }

    [Fact]
    public void ExceptionInsideScope_StillRestoresPreviousContext()
    {
        var context = new AsyncLocalUserContext();
        var actorId = Ids.New();

        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var scope = context.BeginScope(actorId);
            Assert.Equal(actorId, context.UserId);
            throw new InvalidOperationException("boom");
        }));

        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public async Task ConcurrentAsyncFlows_DoNotLeakActorsBetweenTasks()
    {
        var context = new AsyncLocalUserContext();
        var actorA = Ids.New();
        var actorB = Ids.New();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var taskA = Task.Run(async () =>
        {
            using var scope = context.BeginScope(actorA);
            await gate.Task;
            Assert.True(context.IsAuthenticated);
            Assert.Equal(actorA, context.UserId);
        });

        var taskB = Task.Run(async () =>
        {
            using var scope = context.BeginScope(actorB);
            await gate.Task;
            Assert.True(context.IsAuthenticated);
            Assert.Equal(actorB, context.UserId);
        });

        gate.SetResult();
        await Task.WhenAll(taskA, taskB);

        Assert.False(context.IsAuthenticated);
        Assert.Null(context.UserId);
    }

    [Fact]
    public void SeparateInstances_AreIndependent()
    {
        var ctx1 = new AsyncLocalUserContext();
        var ctx2 = new AsyncLocalUserContext();
        var actorId = Ids.New();

        using (ctx1.BeginScope(actorId))
        {
            Assert.Equal(actorId, ctx1.UserId);
            Assert.False(ctx2.IsAuthenticated);
            Assert.Null(ctx2.UserId);
        }
    }
}

