using ResearchFi.Publication;
using PublicationModel = ResearchFi.Publication.Publication;
using PublicationOrganization = ResearchFi.Publication.Organization;

namespace ResearchFi.Query;

/// <summary>
/// Query parameters for searching publications.
/// </summary>
/// <see cref="PublicationModel"/>
public class GetPublicationsQueryParameters
{
    /// <summary>
    /// The field name contains text.
    /// </summary>
    /// <see cref="PublicationModel.Name"/>
    public string? Name { get; set; }

    /// <summary>
    /// The field originalPublicationId is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.OriginalPublicationId"/>
    public string? OriginalPublicationId { get; set; }

    /// <summary>
    /// The field publicationYear is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.PublicationYear"/>
    public string? PublicationYear { get; set; }

    /// <summary>
    /// The field authorsText contains text.
    /// </summary>
    /// <see cref="PublicationModel.AuthorsText"/>
    public string? AuthorsText { get; set; }

    /// <summary>
    /// Table organizations contains an organization whose field Id is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.Organizations"/>
    /// <see cref="PublicationOrganization.Id"/>
    public string? OrganizationId { get; set; }

    /// <summary>
    /// Table organization contains an organization in which the table Units has a unit whose field Id is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.Organizations"/>
    /// <see cref="PublicationOrganization.Units"/>
    /// <see cref="OrganizationUnit.Id"/>
    public string? OrganizationUnitId { get; set; }

    /// <summary>
    /// Table Authors contains an author, whose firstNames field contains the text.
    /// </summary>
    /// <see cref="PublicationModel.Authors"/>
    /// <see cref="Author.FirstNames"/>
    public string? AuthorFirstNames { get; set; }

    /// <summary>
    /// Table Authors contains an author, whose lastNames field contains the text.
    /// </summary>
    /// <see cref="PublicationModel.Authors"/>
    /// <see cref="Author.LastName"/>
    public string? AuthorLastName { get; set; }

    /// <summary>
    /// Table Authors contains an author whose orcId field is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.Authors"/>
    /// <see cref="Author.Orcid"/>
    public string? AuthorOrcId { get; set; }

    /// <summary>
    /// The field type:code is exactly equal to the text.
    ///
    /// Code: https://koodistot.suomi.fi/codescheme;registryCode=research;schemeCode=Julkaisutyyppiluokitus
    /// </summary>
    /// <see cref="PublicationModel.Type"/>
    public string? Type { get; set; }

    /// <summary>
    /// The field journalName contains text.
    /// </summary>
    /// <see cref="PublicationModel.JournalName"/>
    public string? JournalName { get; set; }

    /// <summary>
    /// The field conferenceName contains text.
    /// </summary>
    /// <see cref="PublicationModel.ConferenceName"/>
    public string? ConferenceName { get; set; }

    /// <summary>
    /// Table issn contains a value that is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.Issn"/>
    public string? Issn { get; set; }

    /// <summary>
    /// Table isbn contains a value that is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.Isbn"/>
    public string? Isbn { get; set; }

    /// <summary>
    /// The field parentPublication:name contains text.
    /// </summary>
    /// <see cref="PublicationModel.ParentPublication"/>
    /// <see cref="ParentPublication.Name"/>
    public string? ParentPublicationName { get; set; }

    /// <summary>
    /// The field parentPublication:publisher contains text.
    /// </summary>
    /// <see cref="PublicationModel.ParentPublication"/>
    /// <see cref="ParentPublication.Publisher"/>
    public string? ParentPublicationPublisher { get; set; }

    /// <summary>
    /// The field publisherName contains text.
    /// </summary>
    /// <see cref="PublicationModel.PublisherName"/>
    public string? PublisherName { get; set; }

    /// <summary>
    /// The field jufoCode contains text.
    /// </summary>
    /// <see cref="PublicationModel.JufoCode"/>
    public string? JufoCode { get; set; }

    /// <summary>
    /// The field jufoCodeRecorded contains text. Recorded as part of national publication data collection.
    /// </summary>
    /// <see cref="PublicationModel.JufoCodeRecorded"/>
    public string? JufoCodeRecorded { get; set; }

    /// <summary>
    /// The field jufoClass is exactly equal to text.
    /// 
    /// Code: https://koodistot.suomi.fi/codescheme;registryCode=research;schemeCode=Julkaisufoorumiluokitus
    /// </summary>
    /// <see cref="PublicationModel.JufoClass"/>
    public string? JufoClass { get; set; }

    /// <summary>
    /// The field jufoClassRecorded is exactly equal to text. Recorded as part of national publication data collection.
    /// 
    /// Code: https://koodistot.suomi.fi/codescheme;registryCode=research;schemeCode=Julkaisufoorumiluokitus
    /// </summary>
    /// <see cref="PublicationModel.jufoClassRecorded"/>
    public string? JufoClassRecorded { get; set; }

    /// <summary>
    /// The field doi is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.Doi"/>
    public string? Doi { get; set; }

    /// <summary>
    /// Table keywords contains a keyword whose field value is exactly equal to the text. It is possible to define several values separated by a comma.
    /// </summary>
    /// <see cref="PublicationModel.Keywords"/>
    /// <see cref="ResearchFi.Keyword.Value"/>
    public string? Keywords { get; set; }

    /// <summary>
    /// The field publisherOpenAccess:code is exactly equal to the text.
    ///
    /// Code: https://koodistot.suomi.fi/codescheme;registryCode=research;schemeCode=JulkaisuKanavaOA
    /// </summary>
    /// <see cref="PublicationModel.PublisherOpenAccess"/>
    public string? PublisherOpenAccess { get; set; }

    /// <summary>
    /// The field reportingYear is exactly equal to the text.
    /// </summary>
    /// <see cref="PublicationModel.ReportingYear"/>
    public string? ReportingYear { get; set; }

    /// <summary>
    /// The field status is exactly equal to the text.
    ///
    /// Code: https://koodistot.suomi.fi/codescheme;registryCode=research;schemeCode=julkaisuntila
    /// </summary>
    /// <see cref="PublicationModel.Status"/>
    public string? Status { get; set; }

    /// <summary>
    /// Created at the earliest. Date format yyyy-mm-dd
    /// </summary>
    /// <see cref="PublicationModel.Created"/>
    public string? CreatedFrom { get; set; }

    /// <summary>
    /// Created at the latest. Date format yyyy-mm-dd
    /// </summary>
    /// <see cref="PublicationModel.Created"/>
    public string? CreatedTo { get; set; }

    /// <summary>
    /// Edited at the earliest. Date format yyyy-mm-dd
    /// </summary>
    /// <see cref="PublicationModel.Modified"/>
    public string? ModifiedFrom { get; set; }

    /// <summary>
    /// Edited at the latest. Date format yyyy-mm-dd
    /// </summary>
    /// <see cref="PublicationModel.Modified"/>
    public string? ModifiedTo { get; set; }

    /// <summary>
    /// If the selection is true, publication information sent by individual organisations related to co-publications as part of national publication data collection will be returned. Not returned by default.
    /// </summary>
    public bool? ShowOrganisationPartofCoPublication { get; set; }

    /// <summary>
    /// If the selection is true, combined information of co-publications based on national publication data collection will be filtered out. Returned by default.
    /// </summary>
    public bool? HideCoPublications { get; set; }
}