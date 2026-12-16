using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ONIONARCH.Application.Abstractions;
using ONIONARCH.Presentation.API.Extensions;

namespace ONIONARCH.Tests.PresentationTests.Api;

/// <summary>
/// Unit tests for <see cref="ResultExtensions"/>, the single mapping from <see cref="Result{T}"/> to an
/// HTTP response used by every controller action.
/// </summary>
[TestFixture]
public class ResultExtensionsTests
{
    /// <summary>A bare controller to call the MVC result helpers on.</summary>
    private TestController controller = null!;

    /// <summary>Creates the controller with request services attached.</summary>
    [SetUp]
    public void SetUp()
    {
        controller = new TestController().WithHttpContext();
    }

    /// <summary>Verifies that a success becomes 200 OK carrying the value.</summary>
    [Test]
    public void ToActionResult_Should_ReturnOk_WithTheValue_OnSuccess()
    {
        var response = Result<int>.Success(5).ToActionResult(controller);

        Assert.That(response, Is.TypeOf<OkObjectResult>().With.Property(nameof(OkObjectResult.Value)).EqualTo(5));
    }

    /// <summary>
    /// Verifies that each expected failure type maps to its HTTP status, with the error as the body.
    /// </summary>
    /// <param name="errorType">The failure type.</param>
    /// <param name="expectedStatus">The status code it should produce.</param>
    [TestCase(ResultErrorType.NotFound, StatusCodes.Status404NotFound)]
    [TestCase(ResultErrorType.Validation, StatusCodes.Status400BadRequest)]
    [TestCase(ResultErrorType.Conflict, StatusCodes.Status409Conflict)]
    public void ToActionResult_Should_MapEachFailureType_ToItsStatusCode(ResultErrorType errorType, int expectedStatus)
    {
        var response = (ObjectResult)Result<int>.Failure("nope", errorType).ToActionResult(controller);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
            Assert.That(response.Value, Is.EqualTo("nope"));
        }
    }

    /// <summary>
    /// Verifies that an error type the switch does not know about falls back to a 500 problem-details
    /// response carrying the error as its detail.
    /// </summary>
    [Test]
    public void ToActionResult_Should_ReturnProblemDetails_ForAnUnknownErrorType()
    {
        var response = (ObjectResult)Result<int>.Failure("broken", (ResultErrorType)999).ToActionResult(controller);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError));
            Assert.That(response.Value, Is.TypeOf<ProblemDetails>()
                .With.Property(nameof(ProblemDetails.Detail)).EqualTo("broken"));
        }
    }

    /// <summary>Verifies that the projecting overload returns 200 OK carrying the projected value.</summary>
    [Test]
    public void ToActionResult_WithProjection_Should_ReturnOk_WithTheProjectedValue()
    {
        var response = Result<int>.Success(5).ToActionResult(controller, value => $"#{value}");

        Assert.That(response, Is.TypeOf<OkObjectResult>().With.Property(nameof(OkObjectResult.Value)).EqualTo("#5"));
    }

    /// <summary>Verifies that the projecting overload maps failures without calling the projection.</summary>
    [Test]
    public void ToActionResult_WithProjection_Should_NotProject_OnFailure()
    {
        bool projected = false;

        var response = Result<string>.Failure("gone", ResultErrorType.NotFound)
            .ToActionResult(controller, value => { projected = true; return value; });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response, Is.TypeOf<NotFoundObjectResult>());
            Assert.That(projected, Is.False);
        }
    }

    /// <summary>
    /// Documents current behavior: a success carrying a null value is not projected and falls through
    /// to the error mapping. A successful result's <see cref="P:ONIONARCH.Application.Abstractions.Result`1.ErrorType"/> is the enum default
    /// (<see cref="ResultErrorType.NotFound"/>), so it becomes 404 with no body.
    /// </summary>
    [Test]
    public void ToActionResult_WithProjection_Should_ReturnNotFound_ForASuccessWithANullValue()
    {
        var response = Result<string?>.Success(null).ToActionResult(controller, value => value);

        Assert.That(response, Is.TypeOf<NotFoundObjectResult>().With.Property(nameof(ObjectResult.Value)).Null);
    }

    /// <summary>A controller with no actions, used only as the target of the result helpers.</summary>
    private sealed class TestController : ControllerBase;
}
