using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;
using Reviews.Application.Reviews.Commands.AddComment;
using Reviews.Application.Reviews.Commands.CreateReview;
using Reviews.Application.Reviews.Commands.DeleteReview;
using Reviews.Application.Reviews.Commands.PublishReview;
using Reviews.Application.Reviews.Commands.UpdateReview;
using Reviews.Application.Reviews.Queries.GetReviewById;
using Reviews.Application.Reviews.Queries.GetReviewsList;

namespace Reviews.WebApi.Controllers;

/// <summary>
/// Відгуки. Кожна операція — команда або запит MediatR; контролер не містить
/// бізнес-логіки й не звертається до MongoDB.
/// </summary>
[Route("api/reviews")]
public class ReviewsController : ApiControllerBase
{
    private readonly IMapper _mapper;

    public ReviewsController(IMapper mapper) => _mapper = mapper;

    /// <summary>Список відгуків: фільтрація та пагінація виконуються в MongoDB.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedList<ReviewListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedList<ReviewListItemDto>>> GetList(
        [FromQuery] GetReviewsListQuery query, CancellationToken ct)
        => Ok(await Sender.Send(query, ct));

    /// <summary>Відгук за ідентифікатором. Версія документа повертається в ETag.</summary>
    [HttpGet("{id}", Name = nameof(GetById))]
    [ProducesResponseType(typeof(ReviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewDto>> GetById(string id, CancellationToken ct)
    {
        var review = await Sender.Send(new GetReviewByIdQuery(id), ct);

        Response.Headers.ETag = $"\"{review.Version}\"";     // для If-Match
        return Ok(review);
    }

    /// <summary>Курсорна пагінація — ефективна для великих наборів.</summary>
    [HttpGet("cursor")]
    [ProducesResponseType(typeof(CursorPage<ReviewListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<CursorPage<ReviewListItemDto>>> GetByCursor(
        [FromServices] IReviewQueries queries,
        [FromQuery] long? productId = null,
        [FromQuery] string? cursor = null,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => Ok(await queries.GetPageAfterAsync(productId, cursor, Math.Clamp(pageSize, 1, 100), ct));

    /// <summary>Середній рейтинг товару (aggregation pipeline).</summary>
    [HttpGet("~/api/products/{productId:long}/rating")]
    [ProducesResponseType(typeof(ProductRatingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductRatingDto>> GetProductRating(
        [FromServices] IReviewQueries queries, long productId, CancellationToken ct)
    {
        var rating = await queries.GetProductRatingAsync(productId, ct);
        return rating is null ? NotFound() : Ok(rating);
    }

    /// <summary>Створює відгук. Повертає 201 із рядковим ObjectId у Location.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(object), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateReviewRequest request, CancellationToken ct)
    {
        var command = _mapper.Map<CreateReviewCommand>(request);
        var id = await Sender.Send(command, ct);

        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }

    /// <summary>
    /// Оновлює відгук з оптимістичною конкурентністю: очікувана версія
    /// передається заголовком If-Match (значення з ETag).
    /// </summary>
    [HttpPut("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        string id,
        [FromBody] UpdateReviewRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken ct)
    {
        if (!long.TryParse(ifMatch?.Trim('"'), out var expectedVersion))
            return Problem(
                title: "Відсутній або некоректний заголовок If-Match",
                detail: "Передайте версію документа з ETag попереднього GET.",
                statusCode: StatusCodes.Status400BadRequest);

        await Sender.Send(new UpdateReviewCommand(id, request.Rating, request.Text, expectedVersion), ct);
        return NoContent();
    }

    /// <summary>Публікує відгук (повторна публікація → 409).</summary>
    [HttpPost("{id}/publish")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish(string id, CancellationToken ct)
    {
        await Sender.Send(new PublishReviewCommand(id), ct);
        return NoContent();
    }

    /// <summary>Додає коментар у вбудований масив відгуку.</summary>
    [HttpPost("{id}/comments")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddComment(string id, [FromBody] AddCommentRequest request, CancellationToken ct)
    {
        await Sender.Send(new AddCommentCommand(id, request.Author, request.Text), ct);
        return NoContent();
    }

    /// <summary>М'яко видаляє відгук.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        await Sender.Send(new DeleteReviewCommand(id), ct);
        return NoContent();
    }
}
