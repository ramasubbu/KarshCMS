using KarshCMS.Core.Products;

namespace KarshCMS.Apps;

/// <summary>Every complete application. Add new ones here and in products.props.</summary>
public static class ProductList
{
    public static readonly ProductApp[] All = [new KarshCrm.Cms.CrmApp(), new KarshErp.Cms.ErpApp(), KarshRetailer.Cms.RetailerApp.One, FarmTractor.Cms.FarmApp.One,
        LakshmiBeautyParlour.Cms.ParlourApp.One, KarshResto.Cms.RestoApp.One, RamPortfolio.Cms.PortfolioApp.One, BlazorAppVideoPlayer.Cms.PlayerApp.One];
}
