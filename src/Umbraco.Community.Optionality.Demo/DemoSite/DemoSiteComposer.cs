using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Notifications;

namespace Umbraco.Community.Optionality.Demo.DemoSite;

public class DemoSiteComposer : IComposer
{
    // In this order: the list editors and the segment demo use what DemoSiteSeeder creates.
    public void Compose(IUmbracoBuilder builder) =>
        builder
            .AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, DemoSiteSeeder>()
            .AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, ListEditorsDemoSeeder>()
            .AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, SegmentDemoSeeder>();
}
