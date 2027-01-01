using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.ProposeNote;
using PrivateAI.Memory.Domain;

namespace PrivateAI.UnitTests.Application.Notes;

/// <summary>The repositories and the unit of work of the Memory module on one list. Whose notes they are is tested on PostgreSQL.</summary>
internal sealed class InMemoryNotes : INoteRepository, IProposalRepository, IMemorySettingsRepository, IMemoryReadOnlyRepository, IMemoryUnitOfWork
{
    private readonly List<MemoryNote> _saved = [];
    private readonly List<MemoryNote> _added = [];
    private readonly List<MemoryProposal> _proposals = [];
    private readonly List<MemoryProposal> _addedProposals = [];

    public IReadOnlyList<MemoryNote> Saved => _saved;

    public IReadOnlyList<MemoryProposal> Proposals => _proposals;

    public MemorySettings? Settings { get; private set; }

    public int SaveCount { get; private set; }

    public void Seed(params MemoryNote[] notes) => _saved.AddRange(notes);

    public Task<IReadOnlyList<MemoryNote>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MemoryNote>>([.. _saved.OrderBy(note => note.ChangedAt)]);

    public Task<MemoryNote?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(_saved.Find(note => note.Id == id));

    public void Add(MemoryNote note) => _added.Add(note);

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(_saved.RemoveAll(note => note.Id == id) > 0);

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken) => Task.FromResult(_saved.RemoveAll(_ => true));

    public Task<MemorySettings?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Settings);

    public void Add(MemorySettings settings) => Settings = settings;

    public Task<bool> IsOnAsync(CancellationToken cancellationToken) => Task.FromResult(Settings?.IsOn != false);

    public Task<IReadOnlyList<SavedNote>> ListNotesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SavedNote>>([.. _saved.OrderByDescending(note => note.ChangedAt).Select(SavedNote.Of)]);

    public Task<ProposalsSoFar> ReadProposalsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new ProposalsSoFar(
            [.. _proposals.Where(proposal => proposal.Status == ProposalStatus.Open).Select(OpenProposal.Of)],
            _proposals.Count(proposal => proposal.Status == ProposalStatus.Saved),
            _proposals.Count(proposal => proposal.Status == ProposalStatus.Ignored)));

    public void Add(MemoryProposal proposal) => _addedProposals.Add(proposal);

    Task<IReadOnlyList<MemoryProposal>> IProposalRepository.ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MemoryProposal>>([.. _proposals]);

    Task<MemoryProposal?> IProposalRepository.GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_proposals.Find(proposal => proposal.Id == id));

    Task IProposalRepository.DeleteAllAsync(CancellationToken cancellationToken)
    {
        _proposals.Clear();
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _proposals.AddRange(_addedProposals);
        _addedProposals.Clear();
        _saved.AddRange(_added);
        _added.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }
}
