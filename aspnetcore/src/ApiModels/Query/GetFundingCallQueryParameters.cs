using ResearchFi.FundingCall;
using FundingCallModel = ResearchFi.FundingCall.FundingCall;

namespace ResearchFi.Query;

/// <summary>
/// Query parameters for searching funding calls.
/// </summary>
/// <see cref="FundingCallModel"/>
public class GetFundingCallQueryParameters
{
    /// <summary>
    /// One of the fields nameFi, nameSV, nameEn contains the full text.
    /// </summary>
    /// <see cref="FundingCallModel.NameFi"/>
    /// <see cref="FundingCallModel.NameSv"/>
    /// <see cref="FundingCallModel.NameEn"/>
    public string? Name { get; set; }

    /// <summary>
    /// One of the field foundation subfields nameFi, nameSV, nameEn contains the full text.
    /// </summary>
    /// <see cref="FundingCallModel.Foundations"/>
    /// <see cref="Foundation.NameFi"/>
    /// <see cref="Foundation.NameSv"/>
    /// <see cref="Foundation.NameEn"/>
    public string? FoundationName { get; set; }

    /// <summary>
    /// The field foundation.foundationBusinessId is exactly equal to the text.
    /// </summary>
    /// <see cref="FundingCallModel.Foundations"/>
    /// <see cref="Foundation.BusinessId"/>
    public string? FoundationBusinessId { get; set; }

    /// <summary>
    /// The field categories.codeValue is exactly equal to the text. 
    /// 
    /// Code: https://uri.suomi.fi/codelist/research/auroran_alat
    /// </summary>
    /// <see cref="FundingCallModel.Categories"/>
    public string? Category { get; set; }

    /// <summary>
    /// The search will start at the earliest. CallProgrammeOpenDate must be the equal or greater than the date. Date format yyyy-mm-dd.
    /// </summary>
    /// <see cref="FundingCallModel.CallProgrammeOpenDate"/>
    public DateTime? DateFrom { get; set; }

    /// <summary>
    /// The search will end at the latest. CallProgrammeOpenDate must be the equal or less than the date. Date format yyyy-mm-dd.
    /// </summary>
    /// <see cref="FundingCallModel.CallProgrammeDueDate"/>
    public DateTime? DateTo { get; set; }
}