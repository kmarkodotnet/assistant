using FamilyOs.Application.Abstractions.Common;
using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Abstractions;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Application.Users.Commands;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Users;

public sealed class PatchUserAccountCommandHandlerTests
{
    private static UserAccount CreateAccount(UserRole role, bool isActive = true)
    {
        var account = UserAccount.Create(
            familyMemberId: Guid.NewGuid(),
            googleSubject: $"sub-{Guid.NewGuid()}",
            email: $"{Guid.NewGuid()}@test.local",
            displayName: "Test User",
            role: role);
        if (!isActive)
            account.SetActive(false);
        return account;
    }

    private static IFamilyOsDbContext CreateDb(List<UserAccount> accounts)
    {
        var db = Substitute.For<IFamilyOsDbContext>();
        var userAccountsSet = MockDbSet.Create(accounts);
        db.UserAccounts.Returns(userAccountsSet);
        db.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        return db;
    }

    private static PatchUserAccountCommandHandler CreateHandler(IFamilyOsDbContext db)
    {
        var currentUser = Substitute.For<ICurrentUserAccessor>();
        var auditLogger = Substitute.For<IAuditLogger>();
        return new PatchUserAccountCommandHandler(db, currentUser, auditLogger);
    }

    [Fact]
    public async Task Handle_DemotingTheLastActiveAdmin_ThrowsConflictException()
    {
        // Arrange — BUG-10: only one active Admin exists in the system.
        var lastAdmin = CreateAccount(UserRole.Admin);
        var db = CreateDb([lastAdmin]);
        var handler = CreateHandler(db);

        // Act
        var act = async () => await handler.Handle(
            new PatchUserAccountCommand(lastAdmin.Id, Role: "Adult", IsActive: null),
            CancellationToken.None);

        // Assert — role must stay Admin, no changes persisted
        await act.Should().ThrowAsync<ConflictException>();
        lastAdmin.Role.Should().Be(UserRole.Admin);
        await db.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_DeactivatingTheLastActiveAdmin_ThrowsConflictException()
    {
        var lastAdmin = CreateAccount(UserRole.Admin);
        var db = CreateDb([lastAdmin]);
        var handler = CreateHandler(db);

        var act = async () => await handler.Handle(
            new PatchUserAccountCommand(lastAdmin.Id, Role: null, IsActive: false),
            CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>();
        lastAdmin.IsActive.Should().BeTrue();
        await db.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_DemotingAnAdmin_WhenAnotherActiveAdminExists_Succeeds()
    {
        // Arrange — two active admins, demote one: the other keeps the family covered.
        var admin1 = CreateAccount(UserRole.Admin);
        var admin2 = CreateAccount(UserRole.Admin);
        var db = CreateDb([admin1, admin2]);
        var handler = CreateHandler(db);

        await handler.Handle(
            new PatchUserAccountCommand(admin1.Id, Role: "Adult", IsActive: null),
            CancellationToken.None);

        admin1.Role.Should().Be(UserRole.Adult);
        await db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_DemotingANonAdmin_NeverChecksAdminCount_Succeeds()
    {
        var adult = CreateAccount(UserRole.Adult);
        var db = CreateDb([adult]);
        var handler = CreateHandler(db);

        await handler.Handle(
            new PatchUserAccountCommand(adult.Id, Role: "Child", IsActive: null),
            CancellationToken.None);

        adult.Role.Should().Be(UserRole.Child);
    }
}
