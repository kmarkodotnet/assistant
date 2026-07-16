using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.ToolCalls;
using MediatR;
using NSubstitute;

namespace FamilyOs.Application.Tests.ToolCalls;

/// <summary>
/// 07-llm-melyebb-integracio C2 — the batch handler is a thin loop over the EXACT SAME
/// single-item <see cref="ConfirmToolCallCommand"/> path (token validate, per-item replay guard,
/// execute, audit all live there — see ConfirmToolCallCommandHandlerTests), so these tests only
/// cover the batch-specific behavior: partial failure isolation and the size cap.
/// </summary>
public sealed class ConfirmToolCallBatchCommandHandlerTests
{
    private static ISender SenderReturning(string token, ConfirmToolCallResultDto result)
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<ConfirmToolCallCommand>(c => c.ProposalToken == token), Arg.Any<CancellationToken>())
            .Returns(result);
        return sender;
    }

    [Fact]
    public async Task Handle_AllItemsSucceed_ReturnsExecutedResultsInOrder()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<ConfirmToolCallCommand>(c => c.ProposalToken == "tok-1"), Arg.Any<CancellationToken>())
            .Returns(new ConfirmToolCallResultDto(true, "Deadline", Guid.NewGuid(), "Határidő létrehozva."));
        sender.Send(Arg.Is<ConfirmToolCallCommand>(c => c.ProposalToken == "tok-2"), Arg.Any<CancellationToken>())
            .Returns(new ConfirmToolCallResultDto(true, "Reminder", Guid.NewGuid(), "Emlékeztető létrehozva."));
        var handler = new ConfirmToolCallBatchCommandHandler(sender);

        var results = await handler.Handle(new ConfirmToolCallBatchCommand(["tok-1", "tok-2"]), default);

        results.Should().HaveCount(2);
        results[0].Executed.Should().BeTrue();
        results[0].ResultType.Should().Be("Deadline");
        results[1].Executed.Should().BeTrue();
        results[1].ResultType.Should().Be("Reminder");
    }

    [Fact]
    public async Task Handle_SecondItemFails_FirstResultPreserved_SecondReportsErrorWithoutThrowing()
    {
        // No rollback (C2 "Tilos" — no transactional merge): item 1's already-committed write
        // must stand even though item 2 failed.
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<ConfirmToolCallCommand>(c => c.ProposalToken == "tok-1"), Arg.Any<CancellationToken>())
            .Returns(new ConfirmToolCallResultDto(true, "Deadline", Guid.NewGuid(), "Határidő létrehozva."));
        sender.Send(Arg.Is<ConfirmToolCallCommand>(c => c.ProposalToken == "tok-2"), Arg.Any<CancellationToken>())
            .Returns<ConfirmToolCallResultDto>(_ => throw new ConflictException("Ez a javaslat már végre lett hajtva."));
        var handler = new ConfirmToolCallBatchCommandHandler(sender);

        var results = await handler.Handle(new ConfirmToolCallBatchCommand(["tok-1", "tok-2"]), default);

        results.Should().HaveCount(2);
        results[0].Executed.Should().BeTrue();
        results[1].Executed.Should().BeFalse();
        results[1].Error.Should().Contain("már végre lett hajtva");
    }

    [Fact]
    public async Task Handle_ThirdItemAlsoResolveFailedStyleDomainException_IsCapturedPerItem()
    {
        var sender = SenderReturning("tok-1", new ConfirmToolCallResultDto(true, "Reminder", Guid.NewGuid(), "OK"));
        sender.Send(Arg.Is<ConfirmToolCallCommand>(c => c.ProposalToken == "tok-2"), Arg.Any<CancellationToken>())
            .Returns<ConfirmToolCallResultDto>(_ => throw new UnauthorizedException("A javaslat lejárt vagy érvénytelen."));
        var handler = new ConfirmToolCallBatchCommandHandler(sender);

        var results = await handler.Handle(new ConfirmToolCallBatchCommand(["tok-1", "tok-2"]), default);

        results[1].Executed.Should().BeFalse();
        results[1].Error.Should().Contain("lejárt");
    }

    [Fact]
    public async Task Handle_MoreThanMaxBatchSize_ThrowsValidationWithoutSendingAny()
    {
        var sender = Substitute.For<ISender>();
        var handler = new ConfirmToolCallBatchCommandHandler(sender);

        var act = async () => await handler.Handle(
            new ConfirmToolCallBatchCommand(["a", "b", "c", "d"]), default);

        await act.Should().ThrowAsync<ValidationException>();
        await sender.DidNotReceiveWithAnyArgs().Send(Arg.Any<ConfirmToolCallCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_EmptyList_ThrowsValidation()
    {
        var handler = new ConfirmToolCallBatchCommandHandler(Substitute.For<ISender>());

        var act = async () => await handler.Handle(new ConfirmToolCallBatchCommand([]), default);

        await act.Should().ThrowAsync<ValidationException>();
    }
}
