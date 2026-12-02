using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.ML;
using Microsoft.Extensions.Options;
using TailoredApps.Shared.Mediator.ImageClassification.Domain.DataModel.Models;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;
using TailoredApps.Shared.Mediator.ML.Infrastructure;
using static TailoredApps.Shared.Mediator.ImageClassification.Infrastructure.ImageClassificationOptions;

namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// Provides extension methods for configuring the prediction engine and image classification services
/// in the dependency injection container.
/// </summary>
public static class AddPredictionEngineExtension
{
    /// <summary>
    /// Registers the <see cref="IPredictionEnginePoolAdapter{TData, TPrediction}"/> adapter
    /// for the given prediction engine pool builder.
    /// </summary>
    /// <typeparam name="TData">The input data type for the prediction engine.</typeparam>
    /// <typeparam name="TPrediction">The output prediction type produced by the engine.</typeparam>
    /// <param name="builder">The prediction engine pool builder to extend.</param>
    /// <returns>The original <paramref name="builder"/> instance for chaining.</returns>
    public static PredictionEnginePoolBuilder<TData, TPrediction> AddAdapter<TData, TPrediction>(this PredictionEnginePoolBuilder<TData, TPrediction> builder)
        where TData : class
        where TPrediction : class, new()
    {
        builder.Services.AddSingleton<IPredictionEnginePoolAdapter<TData, TPrediction>, PredictionEnginePoolAdapter<TData, TPrediction>>();
        return builder;
    }

    /// <summary>
    /// Loads the default model of the pool from a file and describes it from the same bytes. Predictions of
    /// a model loaded this way carry <see cref="ImagePrediction.ModelInfo"/>: the name of the file, its
    /// checksum and its version, as they were when this model was loaded.
    /// </summary>
    /// <typeparam name="TData">The input data type for the prediction engine.</typeparam>
    /// <typeparam name="TPrediction">The output prediction type produced by the engine.</typeparam>
    /// <param name="builder">The prediction engine pool builder to extend.</param>
    /// <param name="filePath">The model file.</param>
    /// <param name="watchForChanges">
    /// Whether the pool loads the file again when it changes. Each loaded model keeps its own description.
    /// </param>
    /// <returns>The original <paramref name="builder"/> instance for chaining.</returns>
    /// <remarks>
    /// With the <c>FromFile</c> of ML.NET the model is loaded by code that does not describe it, and a
    /// description read later could belong to another file, so those predictions have no
    /// <see cref="ImagePrediction.ModelInfo"/>.
    /// </remarks>
    public static PredictionEnginePoolBuilder<TData, TPrediction> FromModelFile<TData, TPrediction>(this PredictionEnginePoolBuilder<TData, TPrediction> builder, string filePath, bool watchForChanges = true)
        where TData : class
        where TPrediction : class, new()
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        builder.Services.AddLogging();
        builder.Services.AddTransient<DescribedFileModelLoader>();
        builder.Services.AddOptions<PredictionEnginePoolOptions<TData, TPrediction>>(Options.DefaultName)
            .Configure<DescribedFileModelLoader>((options, loader) =>
            {
                loader.Start(filePath, watchForChanges);
                options.ModelLoader = loader;
            });
        return builder;
    }

    /// <summary>
    /// Registers all image classification services, model helper, and prediction engine configuration
    /// into the dependency injection container.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
    /// <param name="configuration">
    /// An action to configure the <see cref="PredictionEngineServiceConfiguration"/>,
    /// including model registration.
    /// </param>
    /// <returns>The <paramref name="services"/> instance for chaining.</returns>
    public static IServiceCollection AddPredictionEngine(this IServiceCollection services, Action<PredictionEngineServiceConfiguration> configuration)
    {

        services.ConfigureOptions<ImageClassificationConfigureOptions>();
        var serviceConfig = new PredictionEngineServiceConfiguration(services);

        configuration.Invoke(serviceConfig);
        services.AddScoped<IImageClassificationService, ImageClassificationService>();
        services.AddScoped<IModelInfoService, ModelInfoService>();
        services.AddScoped<IModelHelper, ModelHelper>();

        return services;

    }
}
