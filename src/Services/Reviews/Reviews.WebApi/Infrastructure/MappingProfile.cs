using AutoMapper;
using Reviews.Application.Reviews.Commands.CreateReview;
using Reviews.WebApi.Controllers;

namespace Reviews.WebApi.Infrastructure;

/// <summary>
/// Профіль мапінгу Presentation: HTTP-запити → команди MediatR.
/// Перетворення сутностей у DTO (ObjectId → string, розгортання Value Objects,
/// вкладених масивів) виконують проєкції в IReviewQueries — з бази одразу
/// вибираються лише потрібні поля.
/// </summary>
public sealed class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<CreateReviewRequest, CreateReviewCommand>()
            .ConstructUsing(src => new CreateReviewCommand(
                src.ProductId,
                src.ProductName,
                src.CustomerId,
                src.DisplayName,
                src.IsVerifiedBuyer,
                src.Rating,
                src.Text,
                src.Photos));
    }
}
