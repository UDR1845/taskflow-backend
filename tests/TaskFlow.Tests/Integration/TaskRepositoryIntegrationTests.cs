using TaskFlow.Access.Repository.Batch;
using TaskFlow.Access.Repository.Tasks;
using TaskFlow.Models.Batch;
using TaskFlow.Models.Errors;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Tests.Integration;

[Collection(OracleTestGroup.Name)]
[Trait("Category", "Integration")]
public class TaskRepositoryIntegrationTests(OracleFixture fixture)
{
    private readonly TaskRepository _tasks = new(fixture.Factory);
    private readonly BatchRepository _batch = new(fixture.Factory);

    private static string Title(string name) => $"{OracleFixture.Prefix} {name} {Guid.NewGuid().ToString("N")[..8]}";

    [Fact]
    public async Task Crud_round_trip_through_stored_procedures()
    {
        var title = Title("crud");
        var id = await _tasks.CreateAsync(new TaskWriteRequest(title, "desc", "Alta", new DateOnly(2030, 1, 15)));

        var created = await _tasks.GetAsync(id);
        Assert.Equal(title, created.Title);
        Assert.Equal("Alta", created.Priority);
        Assert.Equal(new DateOnly(2030, 1, 15), created.DueDate);
        Assert.False(created.Completed);

        await _tasks.UpdateAsync(id, new TaskWriteRequest(title + "!", "nueva", "Baja", null));
        var updated = await _tasks.GetAsync(id);
        Assert.Equal("Baja", updated.Priority);
        Assert.Null(updated.DueDate);

        Assert.True(await _tasks.ToggleAsync(id));
        Assert.False(await _tasks.ToggleAsync(id));

        await _tasks.DeleteAsync(id);
        var ex = await Assert.ThrowsAsync<BusinessException>(() => _tasks.GetAsync(id));
        Assert.Equal(ErrorKind.NotFound, ex.Kind);
        Assert.Equal(-20001, ex.Code);
    }

    [Fact]
    public async Task Create_with_invalid_priority_is_rejected_and_nothing_is_persisted()
    {
        var title = Title("rollback-create");

        var ex = await Assert.ThrowsAsync<BusinessException>(
            () => _tasks.CreateAsync(new TaskWriteRequest(title, null, "Urgente", null)));

        Assert.Equal(ErrorKind.Validation, ex.Kind);
        Assert.Equal(-20003, ex.Code);
        var page = await _tasks.ListAsync(new TaskQuery(Search: title));
        Assert.Equal(0, page.Total);
    }

    [Fact]
    public async Task Failed_update_rolls_back_to_previous_state()
    {
        var title = Title("rollback-update");
        var id = await _tasks.CreateAsync(new TaskWriteRequest(title, "original", "Media", null));

        var ex = await Assert.ThrowsAsync<BusinessException>(
            () => _tasks.UpdateAsync(id, new TaskWriteRequest(new string('x', 81), "cambio", "Alta", null)));

        Assert.Equal(-20006, ex.Code);
        var unchanged = await _tasks.GetAsync(id);
        Assert.Equal(title, unchanged.Title);
        Assert.Equal("original", unchanged.Description);
        Assert.Equal("Media", unchanged.Priority);
    }

    [Fact]
    public async Task List_paginates_filters_and_normalizes_page_size()
    {
        var marker = Title("page");
        for (var i = 0; i < 12; i++)
        {
            await _tasks.CreateAsync(new TaskWriteRequest($"{marker} {i:00}", null, i % 2 == 0 ? "Alta" : "Baja", null));
        }

        var page2 = await _tasks.ListAsync(new TaskQuery(Search: marker, Priority: "Alta", Sort: "oldest", Page: 2, PageSize: 4));
        Assert.Equal(6, page2.Total);
        Assert.Equal(2, page2.Items.Count);
        Assert.All(page2.Items, t => Assert.Equal("Alta", t.Priority));

        var clamped = await _tasks.ListAsync(new TaskQuery(Search: marker, PageSize: 500));
        Assert.Equal(100, clamped.PageSize);
    }

    [Theory]
    [InlineData("Archivadas", "recent", 1, -20005)]
    [InlineData("Todas", "random", 1, -20005)]
    [InlineData("Todas", "recent", 0, -20004)]
    public async Task List_rejects_invalid_arguments(string status, string sort, int page, int expectedCode)
    {
        var ex = await Assert.ThrowsAsync<BusinessException>(
            () => _tasks.ListAsync(new TaskQuery(Status: status, Sort: sort, Page: page)));

        Assert.Equal(expectedCode, ex.Code);
    }

    [Fact]
    public async Task Bulk_import_of_10000_rows_inserts_valid_and_reports_rejected()
    {
        var rows = Enumerable.Range(1, 10_000)
            .Select(i => new BatchTaskRow($"{OracleFixture.Prefix} bulk {i}", "carga", i % 3 == 0 ? "Alta" : "Media",
                $"2031-01-{1 + (i % 28):00}"))
            .ToList();
        rows[100] = rows[100] with { Priority = "Urgente" };
        rows[200] = rows[200] with { Title = null };
        rows[300] = rows[300] with { DueDate = "2031-02-30" };

        var result = await _batch.ImportAsync(new TaskBatch(OracleFixture.Prefix, rows));

        Assert.Equal(10_000, result.Total);
        Assert.Equal(9_997, result.Inserted);
        Assert.Equal(3, result.Rejected);
        var errors = await _batch.GetErrorsAsync(result.BatchId);
        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public async Task Concurrent_requests_share_the_connection_pool()
    {
        var marker = Title("pool");
        var creates = Enumerable.Range(0, 40)
            .Select(i => _tasks.CreateAsync(new TaskWriteRequest($"{marker} {i}", null, "Media", null)));

        var ids = await Task.WhenAll(creates);

        Assert.Equal(40, ids.Distinct().Count());
        var page = await _tasks.ListAsync(new TaskQuery(Search: marker, PageSize: 100));
        Assert.Equal(40, page.Total);
    }

    [Fact]
    public async Task Summary_is_consistent()
    {
        var summary = await _tasks.GetSummaryAsync();

        Assert.Equal(summary.Total, summary.Pending + summary.Completed);
        Assert.True(summary.Overdue <= summary.Pending);
    }
}
