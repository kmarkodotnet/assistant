using FamilyOs.Application.Search.Dtos;
using FamilyOs.Application.Search.Handlers;
using MediatR;

namespace FamilyOs.Application.Search;

public sealed class SearchHandler : IRequestHandler<SearchCommand, SearchResponse>
{
    private readonly FilterSearchHandler _filterHandler;
    private readonly FtsSearchHandler _ftsHandler;
    private readonly SemanticSearchHandler _semanticHandler;
    private readonly HybridSearchHandler _hybridHandler;
    private readonly QaHandler _qaHandler;
    private readonly CommandHandler _commandHandler;
    private readonly AgentSearchHandler _agentHandler;
    private readonly QueryModeRouter _modeRouter;

    public SearchHandler(
        FilterSearchHandler filterHandler,
        FtsSearchHandler ftsHandler,
        SemanticSearchHandler semanticHandler,
        HybridSearchHandler hybridHandler,
        QaHandler qaHandler,
        CommandHandler commandHandler,
        AgentSearchHandler agentHandler,
        QueryModeRouter modeRouter)
    {
        _filterHandler = filterHandler;
        _ftsHandler = ftsHandler;
        _semanticHandler = semanticHandler;
        _hybridHandler = hybridHandler;
        _qaHandler = qaHandler;
        _commandHandler = commandHandler;
        _agentHandler = agentHandler;
        _modeRouter = modeRouter;
    }

    public async Task<SearchResponse> Handle(SearchCommand command, CancellationToken cancellationToken)
    {
        var req = command.Request;
        var userId = command.UserId;

        var mode = req.Mode;

        if (mode == SearchMode.Auto)
            (mode, req) = await _modeRouter.ClassifyModeAsync(req, userId, cancellationToken);

        return mode switch
        {
            SearchMode.Filter => await _filterHandler.SearchAsync(req, userId, command.UserRole, command.UserFamilyMemberId, cancellationToken),
            SearchMode.Text => await _ftsHandler.SearchAsync(req, userId, command.UserRole, command.UserFamilyMemberId, cancellationToken),
            SearchMode.Semantic => await _semanticHandler.SearchAsync(req, userId, command.UserRole, command.UserFamilyMemberId, cancellationToken),
            SearchMode.Qa => await (req.Stream
                ? _qaHandler.SearchStreamAsync(req, userId, command.UserRole, command.UserFamilyMemberId, cancellationToken)
                : _qaHandler.SearchAsync(req, userId, command.UserRole, command.UserFamilyMemberId, cancellationToken)),
            SearchMode.Command => await _commandHandler.SearchAsync(
                req, userId, command.UserFamilyMemberId, command.UserRole, cancellationToken),
            SearchMode.Agent => await _agentHandler.SearchAsync(
                req, userId, command.UserFamilyMemberId, command.UserRole, cancellationToken),
            _ => await _hybridHandler.SearchAsync(req, userId, command.UserRole, command.UserFamilyMemberId, cancellationToken),
        };
    }
}
