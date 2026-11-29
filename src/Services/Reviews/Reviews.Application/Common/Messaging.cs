using MediatR;

namespace Reviews.Application.Common;

/// <summary>Команда без результату (операція запису).</summary>
public interface ICommand : IRequest { }

/// <summary>Команда з результатом (наприклад, Id створеного документа).</summary>
public interface ICommand<out TResponse> : IRequest<TResponse> { }

/// <summary>Запит (операція читання) — завжди з результатом.</summary>
public interface IQuery<out TResponse> : IRequest<TResponse> { }

/// <summary>Обробник команди без результату.</summary>
public interface ICommandHandler<in TCommand> : IRequestHandler<TCommand>
    where TCommand : ICommand { }

/// <summary>Обробник команди з результатом.</summary>
public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse> { }

/// <summary>Обробник запиту.</summary>
public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse> { }
