using Microsoft.EntityFrameworkCore;
using Moq;

namespace Construction.Core.Domain.Tests;

public static class TestHelpers
{
    public static Mock<DbSet<T>> CreateMockDbSet<T>(List<T> data) where T : class
    {
        var queryable = data.AsQueryable();
        var dbSetMock = new Mock<DbSet<T>>();
        
        dbSetMock.As<IQueryable<T>>().Setup(m => m.Provider).Returns(queryable.Provider);
        dbSetMock.As<IQueryable<T>>().Setup(m => m.Expression).Returns(queryable.Expression);
        dbSetMock.As<IQueryable<T>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
        dbSetMock.As<IQueryable<T>>().Setup(m => m.GetEnumerator()).Returns(queryable.GetEnumerator());
        
        dbSetMock.Setup(m => m.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync((object[] keyValues) => 
                data.FirstOrDefault(e => ((dynamic)e).Id == (Guid)keyValues[0]));
        
        return dbSetMock;
    }

    public static Mock<DbSet<T>> CreateMockDbSetWithFind<T>(List<T> data, Func<object[], T> findFunc) where T : class
    {
        var queryable = data.AsQueryable();
        var dbSetMock = new Mock<DbSet<T>>();
        
        dbSetMock.As<IQueryable<T>>().Setup(m => m.Provider).Returns(queryable.Provider);
        dbSetMock.As<IQueryable<T>>().Setup(m => m.Expression).Returns(queryable.Expression);
        dbSetMock.As<IQueryable<T>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
        dbSetMock.As<IQueryable<T>>().Setup(m => m.GetEnumerator()).Returns(queryable.GetEnumerator());
        
        dbSetMock.Setup(m => m.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(findFunc);
        
        return dbSetMock;
    }

    public static void SetupSaveChanges(Mock<CoreDbContext> dbContextMock, int returnValue = 1)
    {
        dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(returnValue);
    }

    public static void SetupDatabaseTransaction(Mock<CoreDbContext> dbContextMock)
    {
        var transactionMock = new Mock<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction>();
        transactionMock.Setup(x => x.CommitAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        transactionMock.Setup(x => x.RollbackAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var databaseMock = new Mock<Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade>(dbContextMock.Object);
        databaseMock.Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionMock.Object);

        dbContextMock.Setup(x => x.Database).Returns(databaseMock.Object);
    }
}