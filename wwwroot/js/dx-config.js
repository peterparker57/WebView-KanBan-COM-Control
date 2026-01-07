// DevExtreme global configuration
if (typeof DevExpress !== 'undefined') {
    var configOptions = {
        defaultCurrency: 'USD',
        forceIsoDateParsing: true
    };

    // Apply license key if defined (from devextreme-license.js)
    if (typeof window.dxLicenseKey !== 'undefined' && window.dxLicenseKey) {
        configOptions.licenseKey = window.dxLicenseKey;
    }

    DevExpress.config(configOptions);
}
