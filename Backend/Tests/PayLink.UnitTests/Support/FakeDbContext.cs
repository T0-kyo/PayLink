using System.Collections;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using PayLink.Contracts.Data;

namespace PayLink.UnitTests.Support;

/// <summary>
/// Lightweight IApplicationDbContext double that tracks SaveChangesAsync calls AND supports
/// EF Core async LINQ query operators (AsNoTracking, FirstOrDefaultAsync, AnyAsync, CountAsync, ToListAsync).
/// </summary>
public sealed class FakeDbContext : IApplicationDbContext
{
    private readonly Dictionary<Type, object> _sets = new();

    public int SaveCount { get; private set; }

    /// <summary>When set, SaveChangesAsync throws it - lets tests exercise persistence failures.</summary>
    public Exception? SaveException { get; set; }

    public FakeDbContext RegisterSet<TEntity>(List<TEntity> backingStore) where TEntity : class
    {
        _sets[typeof(TEntity)] = new InMemoryDbSet<TEntity>(backingStore);
        return this;
    }

    public DbSet<TEntity> Set<TEntity>() where TEntity : class
    {
        if (_sets.TryGetValue(typeof(TEntity), out var existing))
            return (DbSet<TEntity>)existing;

        var created = new InMemoryDbSet<TEntity>(new List<TEntity>());
        _sets[typeof(TEntity)] = created;
        return created;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;

        if (SaveException is not null)
            throw SaveException;

        return Task.FromResult(1);
    }

    private sealed class InMemoryDbSet<TEntity>(List<TEntity> data)
        : DbSet<TEntity>, IQueryable<TEntity>, IAsyncEnumerable<TEntity>
        where TEntity : class
    {
        private readonly IQueryable<TEntity> _queryable = data.AsQueryable();

        public override IEntityType EntityType => throw new NotSupportedException();

        public override EntityEntry<TEntity> Add(TEntity entity)
        {
            data.Add(entity);
            return null!;
        }

        public override ValueTask<EntityEntry<TEntity>> AddAsync(
            TEntity entity, CancellationToken cancellationToken = default)
        {
            data.Add(entity);
            return ValueTask.FromResult<EntityEntry<TEntity>>(null!);
        }

        public override void AddRange(IEnumerable<TEntity> entities) => data.AddRange(entities);

        public Type ElementType => _queryable.ElementType;
        public Expression Expression => _queryable.Expression;
        public IQueryProvider Provider => new AsyncQueryProvider(_queryable.Provider);

        public IEnumerator<TEntity> GetEnumerator() => data.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new AsyncEnumerator<TEntity>(data.GetEnumerator());
    }

    private sealed class AsyncQueryProvider(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression)
            => new AsyncEnumerable<object>(expression);

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
            => new AsyncEnumerable<TElement>(expression);

        public object? Execute(Expression expression) => inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var expectedResultType = typeof(TResult).GetGenericArguments()[0];
            var executeMethod = typeof(IQueryProvider)
                .GetMethods()
                .First(m => m.Name == nameof(IQueryProvider.Execute) && m.IsGenericMethod)
                .MakeGenericMethod(expectedResultType);

            var result = executeMethod.Invoke(this, [expression]);

            return (TResult)typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(expectedResultType)
                .Invoke(null, [result])!;
        }
    }

    private sealed class AsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public AsyncEnumerable(IEnumerable<T> enumerable) : base(enumerable) { }
        public AsyncEnumerable(Expression expression) : base(expression) { }

        IQueryProvider IQueryable.Provider => new AsyncQueryProvider(this);

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new AsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
    }

    private sealed class AsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;
        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}
