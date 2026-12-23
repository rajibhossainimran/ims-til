namespace IMS.Domain.Constants
{
    /// <summary>Single source of truth for permission names.</summary>
    public static class PermissionModules
    {
        public const string UserManagement = "USER_MANAGEMENT";
        public const string RoleManagement = "ROLE_MANAGEMENT";
        public const string Organization = "ORGANIZATION";
        public const string ApprovalSetup = "APPROVAL_SETUP";
        public const string DataImport = "DATA_IMPORT";

        public const string Category = "CATEGORY";
        public const string Item = "ITEM";
        public const string Unit = "UNIT";
        public const string Supplier = "SUPPLIER";
        public const string Brand = "BRAND";
        public const string Purchase = "PURCHASE";
        public const string MainStore = "MAIN_STORE";
        public const string StockIssue = "STOCK_ISSUE";
        public const string SubStore = "SUB_STORE";
        public const string Distribution = "DISTRIBUTION";
        public const string Receiving = "RECEIVING";
        public const string StockReturn = "STOCK_RETURN";
        public const string Shortage = "SHORTAGE";
        public const string DamagedStock = "DAMAGED_STOCK";
        public const string Dashboard = "DASHBOARD";
        public const string Reports = "REPORTS";
        public const string Project = "PROJECT";
    }

    public static class PermissionActions
    {
        public const string View = "VIEW";
        public const string ViewAll = "VIEW_ALL";
        public const string Create = "CREATE";
        public const string Update = "UPDATE";
        public const string Delete = "DELETE";
        public const string Submit = "SUBMIT";
        public const string ChangeCategory = "CHANGE_CATEGORY";
        public const string Dispatch = "DISPATCH";
        public const string Receive = "RECEIVE";
        public const string Resolve = "RESOLVE";
        public const string Export = "EXPORT";
    }

    /// <summary>
    /// Every permission that exists; the seeder creates exactly these rows. Approving is not a permission:
    /// the roles configured as approval steps decide who may approve.
    /// </summary>
    public static class PermissionCatalog
    {
        private static readonly string[] Crud =
            [PermissionActions.View, PermissionActions.Create, PermissionActions.Update, PermissionActions.Delete];

        private static readonly string[] Voucher =
            [.. Crud, PermissionActions.Submit, PermissionActions.Dispatch];

        public static readonly IReadOnlyDictionary<string, string[]> All = new Dictionary<string, string[]>
        {
            [PermissionModules.UserManagement] = [PermissionActions.View, PermissionActions.Create, PermissionActions.Update],
            [PermissionModules.RoleManagement] = Crud,
            [PermissionModules.Organization] = [PermissionActions.View, PermissionActions.Create, PermissionActions.Update],
            [PermissionModules.ApprovalSetup] = [PermissionActions.View, PermissionActions.Update],
            [PermissionModules.DataImport] = [PermissionActions.Create],
            [PermissionModules.Category] = Crud,
            [PermissionModules.Item] = [.. Crud, PermissionActions.ChangeCategory],
            [PermissionModules.Unit] = Crud,
            [PermissionModules.Supplier] = Crud,
            [PermissionModules.Brand] = Crud,
            [PermissionModules.Purchase] = [.. Crud, PermissionActions.Submit],
            [PermissionModules.MainStore] = [PermissionActions.View],
            [PermissionModules.StockIssue] = Voucher,
            [PermissionModules.SubStore] = [PermissionActions.View, PermissionActions.ViewAll],
            [PermissionModules.Distribution] = Voucher,
            [PermissionModules.Receiving] = [PermissionActions.View, PermissionActions.Receive],
            [PermissionModules.StockReturn] = [PermissionActions.View, PermissionActions.Create],
            [PermissionModules.Shortage] = [PermissionActions.View, PermissionActions.Resolve],
            [PermissionModules.DamagedStock] = [PermissionActions.View, PermissionActions.Resolve],
            [PermissionModules.Dashboard] = [PermissionActions.View],
            [PermissionModules.Reports] = [PermissionActions.View, PermissionActions.Export],
            [PermissionModules.Project] = [PermissionActions.View, PermissionActions.Create, PermissionActions.Update],
        };

        public static string Code(string module, string action) => $"{module}.{action}".ToUpperInvariant();
    }
}
