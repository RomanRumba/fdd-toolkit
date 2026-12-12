namespace Fdd.Core.Abstractions;

/// <summary>A read. Goes straight to its handler, with no pipeline and no tracking.</summary>
public interface IQuery<TResult> : IRequest<TResult>;
