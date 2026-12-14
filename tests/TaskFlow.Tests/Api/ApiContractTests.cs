using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskFlow.Core.Interfaces;
using TaskFlow.Models.Errors;
using TaskFlow.Models.Tasks;

namespace TaskFlow.Tests.Api;

/// <summary>
/// Pruebas de la capa HTTP sin base de datos: verifican que el contrato de errores
/// (BusinessException) se traduzca a los códigos HTTP correctos.
/// </summary>
public class ApiContractTests : IClassFixture<ApiContractTests.Factory>
{
    private readonly HttpClient _client;

    public ApiContractTests(Factory factory) => _client = factory.CreateClient();

    [Theory]
    [InlineData(1, HttpStatusCode.OK)]
    [InlineData(404, HttpStatusCode.NotFound)]
    [InlineData(400, HttpStatusCode.BadRequest)]
    [InlineData(409, HttpStatusCode.Conflict)]
    [InlineData(500, HttpStatusCode.InternalServerError)]
    public async Task Get_maps_business_errors_to_http_status(long id, HttpStatusCode expected)
    {
        var response = await _client.GetAsync(new Uri($"/api/tasks/{id}", UriKind.Relative));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Error_body_is_problem_details_with_contract_code()
    {
        var response = await _client.GetAsync(new Uri("/api/tasks/404", UriKind.Relative));
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, object>>();

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(body);
        Assert.Equal("-20001", body["code"].ToString());
    }

    [Fact]
    public async Task List_binds_query_string_to_parameter_object()
    {
        var response = await _client.GetFromJsonAsync<PagedResult<TaskDto>>(
            new Uri("/api/tasks?status=Pendientes&priority=Alta&search=x&sort=priority&page=2&pageSize=5", UriKind.Relative));

        Assert.NotNull(response);
        Assert.Equal(2, response.Page);
        Assert.Equal(5, response.PageSize);
        Assert.Equal("Pendientes|Alta|x|priority", response.Items[0].Title);
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:TaskFlow", "User Id=x;Password=x;Data Source=//localhost:1/none");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ITasksCore>();
                services.AddSingleton<ITasksCore, StubTasksCore>();
            });
        }
    }

    private sealed class StubTasksCore : ITasksCore
    {
        public Task<TaskDto> GetAsync(long id, CancellationToken cancellationToken = default) => id switch
        {
            404 => throw new BusinessException(ErrorKind.NotFound, -20001, "No existe"),
            400 => throw new BusinessException(ErrorKind.Validation, -20003, "Prioridad inválida"),
            409 => throw new BusinessException(ErrorKind.Conflict, -20007, "Bloqueada"),
            500 => throw new InvalidOperationException("boom"),
            _ => Task.FromResult(Sample(id, "ok"))
        };

        public Task<PagedResult<TaskDto>> ListAsync(TaskQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PagedResult<TaskDto>(
                [Sample(1, $"{query.Status}|{query.Priority}|{query.Search}|{query.Sort}")],
                query.Page, query.PageSize, 1));

        public Task<TaskDto> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(Sample(1, request.Title));

        public Task<TaskDto> UpdateAsync(long id, TaskWriteRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(Sample(id, request.Title));

        public Task<ToggleResultDto> ToggleAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ToggleResultDto(id, true));

        public Task DeleteAsync(long id, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<TaskSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new TaskSummaryDto(1, 1, 0, 0));

        private static TaskDto Sample(long id, string title) =>
            new(id, title, "", "Media", false, DateTime.UtcNow, null, false);
    }
}
