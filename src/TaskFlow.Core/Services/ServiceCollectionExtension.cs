using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Access.Connection;
using TaskFlow.Access.Repository.Batch;
using TaskFlow.Access.Repository.Tasks;
using TaskFlow.Core.Application;
using TaskFlow.Core.Interfaces;

namespace TaskFlow.Core.Services;

public static class ServiceCollectionExtension
{
    public static IServiceCollection RegisterServices(this IServiceCollection services, string connectionString)
    {
        // Singleton: el pool de conexiones es por cadena de conexión y vive todo el proceso.
        services.AddSingleton<IDbConnectionFactory>(new OracleConnectionFactory(connectionString));
        services.AddScoped<ITaskRepository, TaskRepository>();
        services.AddScoped<IBatchRepository, BatchRepository>();
        services.AddScoped<ITasksCore, TasksCore>();
        services.AddScoped<IBatchCore, BatchCore>();
        return services;
    }
}
