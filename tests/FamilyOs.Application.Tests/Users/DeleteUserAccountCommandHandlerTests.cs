using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Common.Errors;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Application.Users.Commands;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Users;

public sealed class DeleteUserAccountCommandHandlerTests
{
    private static UserAccount CreateAccountWithFamilyMember(UserRole role)
    {
        var familyMember = FamilyMember.Create(displayName: "Test Member", relation: Relation.Self);
        var account = UserAccount.Create(
            familyMemberId: familyMember.Id,
            googleSubject: $"sub-{Guid.NewGuid()}",
            email: $"{Guid.NewGuid()}@test.local",
            displayName: "Test User",
            role: role);
        typeof(UserAccount)
            .GetProperty(nameof(UserAccount.FamilyMember))!
            .SetValue(account, familyMember);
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

    [Fact]
    public async Task Handle_DeletingTheLastActiveAdmin_ThrowsConflictException()
    {
        // Arrange — BUG-10: deleting the only active Admin must be refused, not soft-deleted.
        var lastAdmin = CreateAccountWithFamilyMember(UserRole.Admin);
        var db = CreateDb([lastAdmin]);
        var handler = new DeleteUserAccountCommandHandler(db);

        // Act
        var act = async () => await handler.Handle(
            new DeleteUserAccountCommand(lastAdmin.Id), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ConflictException>();
        lastAdmin.DeletedUtc.Should().BeNull();
        await db.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_DeletingAnAdmin_WhenAnotherActiveAdminExists_Succeeds()
    {
        var admin1 = CreateAccountWithFamilyMember(UserRole.Admin);
        var admin2 = CreateAccountWithFamilyMember(UserRole.Admin);
        var db = CreateDb([admin1, admin2]);
        var handler = new DeleteUserAccountCommandHandler(db);

        await handler.Handle(new DeleteUserAccountCommand(admin1.Id), CancellationToken.None);

        admin1.DeletedUtc.Should().NotBeNull();
        await db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_DeletingANonAdmin_Succeeds_EvenAsTheOnlyAccount()
    {
        var adult = CreateAccountWithFamilyMember(UserRole.Adult);
        var db = CreateDb([adult]);
        var handler = new DeleteUserAccountCommandHandler(db);

        await handler.Handle(new DeleteUserAccountCommand(adult.Id), CancellationToken.None);

        adult.DeletedUtc.Should().NotBeNull();
    }
}
