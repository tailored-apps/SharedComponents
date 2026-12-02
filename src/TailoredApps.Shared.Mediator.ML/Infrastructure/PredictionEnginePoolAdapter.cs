using System;
using System.Linq;
using Microsoft.Extensions.ML;
using Microsoft.ML;
using Microsoft.ML.Data;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;

namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// Adapts a <see cref="PredictionEnginePool{TData, TPrediction}"/> to the
/// <see cref="IPredictionEnginePoolAdapter{TData, TPrediction}"/> interface,
/// providing prediction and label extraction capabilities.
/// </summary>
/// <typeparam name="TData">The input data type for the prediction engine.</typeparam>
/// <typeparam name="TPrediction">The output prediction type produced by the engine.</typeparam>
public class PredictionEnginePoolAdapter<TData, TPrediction> : IPredictionEnginePoolAdapter<TData, TPrediction>, IModelBoundPredictionEngine<TData, TPrediction>
    where TData : class
    where TPrediction : class, new()
{
    private readonly PredictionEnginePool<TData, TPrediction> predictionEnginePool;

    /// <summary>
    /// Initializes a new instance of <see cref="PredictionEnginePoolAdapter{TData, TPrediction}"/>.
    /// </summary>
    /// <param name="predictionEngine">The underlying prediction engine pool to wrap.</param>
    public PredictionEnginePoolAdapter(PredictionEnginePool<TData, TPrediction> predictionEngine)
    {
        predictionEnginePool = predictionEngine;

    }

    /// <summary>
    /// Retrieves the class label names from the prediction engine's output schema Score slot annotations.
    /// </summary>
    /// <returns>
    /// An array of label name strings corresponding to the Score column slots; empty when the model has no
    /// Score column or its slots are not named.
    /// </returns>
    public string[] GetLabels()
    {
        return LoadedModelGate.Predict(() =>
        {
            var predictionEngine = predictionEnginePool.GetPredictionEngine();
            try
            {
                return ReadLabels(predictionEngine.OutputSchema);
            }
            finally
            {
                // The engine is only borrowed: without this every call would leave the pool one engine short
                // and make it build another.
                predictionEnginePool.ReturnPredictionEngine(predictionEngine);
            }
        });
    }

    /// <summary>
    /// Runs a prediction and reports the labels of the engine that made it and the model the pool held meanwhile.
    /// </summary>
    ModelBoundPrediction<TPrediction> IModelBoundPredictionEngine<TData, TPrediction>.PredictWithModel(TData example)
    {
        return LoadedModelGate.Predict(() =>
        {
            // Inside the gate a model loaded with FromModelFile cannot be replaced, so the model read here is
            // the one the borrowed engine was built from. Comparing it before and after covers loaders that do
            // not take part in the gate: a change in between means the engine's model is not known.
            var modelBefore = predictionEnginePool.GetModel();
            var predictionEngine = predictionEnginePool.GetPredictionEngine();
            try
            {
                var prediction = predictionEngine.Predict(example);
                var labels = ReadLabels(predictionEngine.OutputSchema);
                var modelAfter = predictionEnginePool.GetModel();
                return new ModelBoundPrediction<TPrediction>(prediction, labels, ReferenceEquals(modelBefore, modelAfter) ? modelBefore : null);
            }
            finally
            {
                predictionEnginePool.ReturnPredictionEngine(predictionEngine);
            }
        });
    }

    private static string[] ReadLabels(DataViewSchema schema)
    {
        var score = schema.GetColumnOrNull("Score");
        if (score == null || score.Value.Annotations.Schema.GetColumnOrNull("SlotNames") == null)
        {
            return Array.Empty<string>();
        }

        var labelBuffer = new VBuffer<ReadOnlyMemory<char>>();
        score.Value.Annotations.GetValue("SlotNames", ref labelBuffer);
        return labelBuffer.DenseValues().Select(l => l.ToString()).ToArray();
    }

    /// <summary>
    /// Runs a prediction on the provided input example using the pooled prediction engine.
    /// </summary>
    /// <param name="example">The input data instance to classify.</param>
    /// <returns>The prediction result of type <typeparamref name="TPrediction"/>.</returns>
    public TPrediction Predict(TData example)
    {
        return LoadedModelGate.Predict(() => predictionEnginePool.Predict<TData, TPrediction>(example));
    }
}
