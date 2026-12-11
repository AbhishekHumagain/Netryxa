using Amazon.S3;

namespace Static.Infrastructure.Services.AmazonService.S3;

public interface IS3ClientFactory
{
    IAmazonS3 GetClientForRegion(Amazon.RegionEndpoint region);
    IAmazonS3 GetDefaultClient();
}