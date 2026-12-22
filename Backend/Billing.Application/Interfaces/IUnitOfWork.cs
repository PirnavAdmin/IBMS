namespace Billing.Application.Interfaces;

using System.Data;

public interface IUnitOfWork
{
    Task BeginTransactionAsync();
    Task BeginTransactionAsync(IsolationLevel isolationLevel) => BeginTransactionAsync();
    Task CommitTransactionAsync();
    Task RollbackTransactionAsync();
}
