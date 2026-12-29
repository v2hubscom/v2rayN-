using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using ServiceLib.Common;
using ServiceLib.Resx;
using ServiceLib.Services;
using Windows.Services.Store;

namespace StoreIntegration;

[SupportedOSPlatform("windows10.0.19041.0")]
public static class WindowsStoreNodeSearchAccess
{
    public static async Task<bool> RequestAsync(nint windowHandle, Func<string, Task<bool>> confirm)
    {
        var storeId = Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(x => x.Key == "NodeSearchSubscriptionStoreId")?.Value;
        StoreContext? context = null;
        StoreSku[]? subscriptionSkus = null;
        var purchased = false;

        async Task InitializeAsync()
        {
            if (context != null)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(storeId))
            {
                throw new InvalidOperationException(ResUI.NodeSearchStoreNotConfigured);
            }

            try
            {
                _ = Windows.ApplicationModel.Package.Current.Id;
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException(ResUI.NodeSearchStorePackageRequired, ex);
            }
            if (windowHandle == 0)
            {
                throw new InvalidOperationException(ResUI.NodeSearchStorePackageRequired);
            }

            var storeContext = StoreContext.GetDefault();
            WinRT.Interop.InitializeWithWindow.Initialize(storeContext, windowHandle);
            var products = await storeContext.GetStoreProductsAsync(["Durable"], [storeId]);
            if (products.ExtendedError != null)
            {
                throw new InvalidOperationException(ResUI.NodeSearchStoreProductInvalid, products.ExtendedError);
            }
            if (!products.Products.TryGetValue(storeId, out var product))
            {
                throw new InvalidOperationException(ResUI.NodeSearchStoreProductInvalid);
            }

            subscriptionSkus = product.Skus.Where(sku => sku.IsSubscription
                && sku.SubscriptionInfo.BillingPeriod == 1
                && sku.SubscriptionInfo.BillingPeriodUnit == StoreDurationUnit.Month).ToArray();
            if (subscriptionSkus.Length == 0)
            {
                throw new InvalidOperationException(ResUI.NodeSearchStoreProductInvalid);
            }
            context = storeContext;
        }

        async Task<bool> HasSubscriptionAsync()
        {
            await InitializeAsync();
            var license = await context!.GetAppLicenseAsync();
            return license.AddOnLicenses.Values.Any(item => item.IsActive
                && item.ExpirationDate > DateTimeOffset.UtcNow
                && subscriptionSkus!.Any(sku => sku.StoreId == item.SkuStoreId));
        }

        async Task<bool> PurchaseAsync()
        {
            await InitializeAsync();
            var sku = subscriptionSkus!.FirstOrDefault(item => !item.IsTrial) ?? subscriptionSkus.First();
            if (!await confirm(string.Format(ResUI.NodeSearchSubscribeConfirm, sku.Price.FormattedPrice)))
            {
                return false;
            }

            var result = await sku.RequestPurchaseAsync();
            if (result.ExtendedError != null)
            {
                throw new InvalidOperationException(
                    string.Format(ResUI.NodeSearchStorePurchaseFailed, result.Status), result.ExtendedError);
            }
            switch (result.Status)
            {
                case StorePurchaseStatus.Succeeded:
                case StorePurchaseStatus.AlreadyPurchased:
                    purchased = true;
                    return true;
                case StorePurchaseStatus.NotPurchased:
                    return false;
                default:
                    throw new InvalidOperationException(
                        string.Format(ResUI.NodeSearchStorePurchaseFailed, result.Status));
            }
        }

        var access = new NodeSearchAccessService(Utils.GetConfigPath("nodeSearchUsage.dat"));
        var granted = await access.RequestAccessAsync(HasSubscriptionAsync, PurchaseAsync);
        if (!granted && purchased)
        {
            throw new InvalidOperationException(ResUI.NodeSearchStoreLicensePending);
        }
        return granted;
    }
}
