namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// A prediction together with what ties it to the model that made it.
/// </summary>
/// <typeparam name="TPrediction">The output prediction type produced by the engine.</typeparam>
internal readonly struct ModelBoundPrediction<TPrediction>
{
    public ModelBoundPrediction(TPrediction prediction, string[] labels, object? model)
    {
        Prediction = prediction;
        Labels = labels;
        Model = model;
    }

    /// <summary>The prediction.</summary>
    public TPrediction Prediction { get; }

    /// <summary>
    /// The labels of the engine that made the prediction, in the order of its scores; empty when the model
    /// does not name its scores.
    /// </summary>
    public string[] Labels { get; }

    /// <summary>
    /// The model the pool held before and after the prediction, used only as its identity;
    /// <see langword="null"/> when the pool replaced the model while the prediction ran.
    /// </summary>
    public object? Model { get; }
}

/// <summary>
/// Implemented by the adapter this library registers: one call that predicts and reports which model did it,
/// so that labels and the model description are never taken from another model than the one that scored.
/// </summary>
/// <typeparam name="TData">The input data type for the prediction engine.</typeparam>
/// <typeparam name="TPrediction">The output prediction type produced by the engine.</typeparam>
internal interface IModelBoundPredictionEngine<in TData, TPrediction>
{
    /// <summary>Runs a prediction and returns it with the labels and the identity of the model that made it.</summary>
    ModelBoundPrediction<TPrediction> PredictWithModel(TData example);
}
