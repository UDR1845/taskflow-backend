using TaskFlow.Access.Repository.Batch;
using TaskFlow.Access.Repository.Tasks;
using TaskFlow.Core.Application;
using TaskFlow.Models.Batch;
using TaskFlow.Models.Errors;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Tests.Unit;

public class TasksCoreTests
{
    private readonly FakeTaskRepository _repository = new();

    [Fact]
    public async Task ListAsync_trims_search_and_turns_blank_into_null()
    {
        var core = new TasksCore(_repository);

        await core.ListAsync(new TaskQuery(Search: "  informe  "));
        Assert.Equal("informe", _repository.LastQuery?.Search);

        await core.ListAsync(new TaskQuery(Search: "   "));
        Assert.Null(_repository.LastQuery?.Search);
    }

    [Fact]
    public async Task CreateAsync_writes_then_reads_back_created_task()
    {
        var core = new TasksCore(_repository);

        var task = await core.CreateAsync(new TaskWriteRequest("Tarea", null, "Alta", null));

        Assert.Equal(_repository.NextId, task.Id);
        Assert.Equal(1, _repository.Creates);
    }

    [Fact]
    public async Task CreateAsync_rejects_null_body()
    {
        var core = new TasksCore(_repository);

        var ex = await Assert.ThrowsAsync<BusinessException>(() => core.CreateAsync(null!));
        Assert.Equal(ErrorKind.Validation, ex.Kind);
        Assert.Equal(0, _repository.Creates);
    }

    [Fact]
    public async Task ToggleAsync_returns_new_state()
    {
        var core = new TasksCore(_repository);

        var result = await core.ToggleAsync(7);

        Assert.Equal(new ToggleResultDto(7, true), result);
    }

    private sealed class FakeTaskRepository : ITaskRepository
    {
        public long NextId { get; } = 42;
        public int Creates { get; private set; }
        public TaskQuery? LastQuery { get; private set; }

        public Task<PagedResult<TaskDto>> ListAsync(TaskQuery query, CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            return Task.FromResult(new PagedResult<TaskDto>([], query.Page, query.PageSize, 0));
        }

        public Task<TaskDto> GetAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskDto(id, "Tarea", "", "Alta", false, DateTime.UtcNow, null, false));

        public Task<long> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken = default)
        {
            Creates++;
            return Task.FromResult(NextId);
        }

        public Task UpdateAsync(long id, TaskWriteRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> ToggleAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task DeleteAsync(long id, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<TaskSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskSummaryDto(0, 0, 0, 0));
    }
}

public class BatchCoreTests
{
    [Fact]
    public async Task ImportAsync_rejects_empty_batch()
    {
        var core = new BatchCore(new FakeBatchRepository());

        var ex = await Assert.ThrowsAsync<BusinessException>(() => core.ImportAsync(new BulkImportRequest("API", [])));
        Assert.Equal(ErrorKind.Validation, ex.Kind);
    }

    [Fact]
    public async Task ImportAsync_rejects_batch_over_limit()
    {
        var rows = Enumerable.Repeat(new BatchTaskRow("t", null, "Alta", null), TaskBatch.MaxRows + 1).ToList();
        var core = new BatchCore(new FakeBatchRepository());

        await Assert.ThrowsAsync<BusinessException>(() => core.ImportAsync(new BulkImportRequest("API", rows)));
    }

    [Fact]
    public async Task ImportAsync_passes_batch_columns_to_repository()
    {
        var repository = new FakeBatchRepository();
        var core = new BatchCore(repository);

        await core.ImportAsync(new BulkImportRequest(null,
        [
            new BatchTaskRow("A", "desc", "Alta", "2030-01-01"),
            new BatchTaskRow("B", null, "Baja", null)
        ]));

        Assert.NotNull(repository.Received);
        Assert.Equal("API", repository.Received.Source);
        Assert.Equal(new List<string?> { "A", "B" }, repository.Received.Titles().ToList());
        Assert.Equal(new List<string?> { "2030-01-01", null }, repository.Received.DueDates().ToList());
    }

    private sealed class FakeBatchRepository : IBatchRepository
    {
        public TaskBatch? Received { get; private set; }

        public Task<BulkImportResult> ImportAsync(TaskBatch batch, CancellationToken cancellationToken = default)
        {
            Received = batch;
            return Task.FromResult(new BulkImportResult(1, batch.Count, batch.Count, 0, 1));
        }

        public Task<IReadOnlyList<BatchRowError>> GetErrorsAsync(long batchId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<BatchRowError>>([]);

        public Task<PurgeResult> PurgeCompletedAsync(int olderThanDays, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PurgeResult(0));
    }
}
