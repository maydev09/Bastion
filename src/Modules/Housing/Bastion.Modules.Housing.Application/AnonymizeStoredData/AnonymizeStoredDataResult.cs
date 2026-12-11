namespace Bastion.Modules.Housing.Application.AnonymizeStoredData;

public sealed record AnonymizeStoredDataResult(
    int PageCount, int AnonymizedPageCount, int FailedPageCount, int AnonymizedOfferCount, int AnonymizedChangeCount);
