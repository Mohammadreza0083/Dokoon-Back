using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Behaviors;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Dokoon.Modules.Sample.Application.TxFixtures
{
    public sealed record DoThing : ICommand<Result>;
    public sealed record ReadThing : IQuery<Result>;
    public sealed record SlowThing : ICommand<Result>, INonTransactionalCommand;
}

namespace Dokoon.BuildingBlocks.Application.Tests
{
    using Dokoon.Modules.Sample.Application.TxFixtures;

    public sealed class TransactionBehaviorTests
    {
        private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
        private IServiceProvider Provider() => new ServiceCollection().AddKeyedSingleton("Sample", _uow).BuildServiceProvider();
        private static CancellationToken Ct => TestContext.Current.CancellationToken;

        [Fact]
        public async Task Successful_command_commits()
        {
            var b = new TransactionBehavior<DoThing, Result>(Provider());
            await b.Handle(new DoThing(), (_, _) => ValueTask.FromResult(Result.Success()), Ct);
            Received.InOrder(() => { _uow.BeginAsync(Arg.Any<CancellationToken>()); _uow.CommitAsync(Arg.Any<CancellationToken>()); });
            await _uow.DidNotReceive().RollbackAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Failed_result_rolls_back()
        {
            var b = new TransactionBehavior<DoThing, Result>(Provider());
            await b.Handle(new DoThing(), (_, _) => ValueTask.FromResult(Result.Failure(CommonErrors.Conflict)), Ct);
            await _uow.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
            await _uow.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Exception_rolls_back_and_rethrows()
        {
            var b = new TransactionBehavior<DoThing, Result>(Provider());
            await Should.ThrowAsync<InvalidOperationException>(async () =>
                await b.Handle(new DoThing(), (_, _) => throw new InvalidOperationException(), Ct));
            await _uow.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Commands_that_save_their_own_rows_hold_no_transaction_while_they_work()
        {
            var b = new TransactionBehavior<SlowThing, Result>(Provider());
            await b.Handle(new SlowThing(), (_, _) => ValueTask.FromResult(Result.Success()), Ct);
            await _uow.DidNotReceive().BeginAsync(Arg.Any<CancellationToken>());
            await _uow.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Queries_are_not_wrapped()
        {
            var b = new TransactionBehavior<ReadThing, Result>(Provider());
            await b.Handle(new ReadThing(), (_, _) => ValueTask.FromResult(Result.Success()), Ct);
            await _uow.DidNotReceive().BeginAsync(Arg.Any<CancellationToken>());
        }
    }
}
