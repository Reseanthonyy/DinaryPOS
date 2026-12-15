using DinaryPOS.Application.Features.Customers.DeleteCustomer;
using DinaryPOS.Application.Features.Customers.GetCustomers;
using DinaryPOS.Application.Features.Customers.SaveCustomer;
using DinaryPOS.Desktop.Features.Customers;
using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class CustomersViewModelTests
{
    private static (CustomersViewModel Vm, FakeCustomerRepository Repo, FakeToastService Toast) CreateHarness()
    {
        var repo = new FakeCustomerRepository();
        var toast = new FakeToastService();
        var get = new GetCustomersHandler(repo);
        var save = new SaveCustomerHandler(repo, TimeProvider.System);
        var del = new DeleteCustomerHandler(repo, TimeProvider.System);
        var vm = new CustomersViewModel(get, save, del, toast);
        return (vm, repo, toast);
    }

    [Fact]
    public async Task CreateEditDuplicateAndDeleteCustomer_ShouldManageDirectoryCleanly()
    {
        var (vm, repo, toast) = CreateHarness();
        var existing = Customer.Create("Ana Ruiz", "555-1111", "ana@correo.com", DateTimeOffset.UtcNow, "Prefiere factura").Value;
        repo.Customers.Add(existing);
        repo.SalesCountByCustomerId[existing.Id] = 3;

        await vm.LoadAsync();
        var first = Assert.Single(vm.Customers);
        Assert.Equal("Ana Ruiz", first.Name);
        Assert.Equal("3 ventas", first.SalesCountText);
        Assert.Equal("Prefiere factura", first.Notes);

        // Create new customer
        vm.NewCustomerCommand.Execute(null);
        Assert.True(vm.IsEditorOpen);
        vm.EditorName = "Carlos Vega";
        vm.EditorPhone = "555-2222";
        vm.EditorNotes = "Entrega martes";
        await vm.SaveCustomerCommand.ExecuteAsync(null);

        Assert.False(vm.IsEditorOpen);
        Assert.Equal(2, vm.Customers.Count);
        Assert.Equal("Cliente creado.", toast.Message);

        // Duplicate name fails validation inside drawer
        vm.NewCustomerCommand.Execute(null);
        vm.EditorName = "Ana Ruiz";
        await vm.SaveCustomerCommand.ExecuteAsync(null);
        Assert.True(vm.IsEditorOpen);
        Assert.True(vm.HasEditorError);
        Assert.Contains("Ana Ruiz", vm.EditorError);
        vm.CancelEditorCommand.Execute(null);

        // Edit existing customer
        first.EditCommand.Execute(null);
        Assert.True(vm.IsEditorOpen);
        vm.EditorName = "Ana Ruiz Gómez";
        vm.EditorNotes = "Nota editada";
        await vm.SaveCustomerCommand.ExecuteAsync(null);
        Assert.False(vm.IsEditorOpen);
        Assert.Contains(vm.Customers, c => c.Name == "Ana Ruiz Gómez" && c.Notes == "Nota editada");

        // Soft-delete with confirmation hides customer and allows reusing name
        var toDelete = vm.Customers.First(c => c.Id == existing.Id);
        toDelete.DeleteCommand.Execute(null);
        Assert.True(vm.IsDeleteConfirmOpen);
        Assert.Contains("3 ventas", vm.DeleteConfirmMessage);

        await vm.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.False(vm.IsDeleteConfirmOpen);
        Assert.Single(vm.Customers);
        Assert.False(repo.Customers.First(c => c.Id == existing.Id).IsActive);
    }
}
