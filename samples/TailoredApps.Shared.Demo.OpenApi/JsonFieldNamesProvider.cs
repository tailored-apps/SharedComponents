using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using TailoredApps.Shared.ExceptionHandling.Interfaces;
using TailoredApps.Shared.ExceptionHandling.Model;
using TailoredApps.Shared.ExceptionHandling.Providers;

namespace TailoredApps.Demo.OpenApi;

/// <summary>
/// The default error response, with the fields named as in the JSON and in the OpenAPI document: FluentValidation says
/// <c>Meals[1].Portions</c>, a client has sent <c>meals[1].portions</c>. Without this a form library does not find the
/// field: <c>form.get('Email')</c> is <c>null</c> in Angular.
/// </summary>
/// <remarks>A property renamed with <c>[JsonPropertyName]</c> needs <c>OverridePropertyName</c> in its validator.</remarks>
public class JsonFieldNamesProvider(IHostEnvironment environment) : IExceptionHandlingProvider
{
    private readonly DefaultExceptionHandlingProvider inner = new(environment);

    /// <inheritdoc/>
    public ExceptionHandlingResultModel Response(Exception exception) => WithJsonNames(inner.Response(exception));

    /// <inheritdoc/>
    public ExceptionHandlingResultModel Response(ModelStateDictionary modelState) => WithJsonNames(inner.Response(modelState));

    private static ExceptionHandlingResultModel WithJsonNames(ExceptionHandlingResultModel model)
        => new(model.ErrorCode, model.Message, model.Errors.Select(error => new ExceptionOrValidationError(JsonPath(error.Field), error.Message)));

    /// <summary>Every part of the path by itself: <c>Address.Street</c> is <c>address.street</c>.</summary>
    private static string JsonPath(string? field)
        => string.Join('.', (field ?? string.Empty).Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
