using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Mvc;
using Shoko.Server.API.Annotations;
using Shoko.Server.API.v3.Models.Shoko;
using Shoko.Server.Repositories;
using Shoko.Server.Services;
using Shoko.Server.Settings;

namespace Shoko.Server.API.v3.Controllers;

[ApiController]
[Route("/api/v{version:apiVersion}/[controller]")]
[ApiV3]
[Authorize]
public class ImportFolderController : BaseController
{
    private readonly ActionService _actionService;
    private readonly ImportFolderIdentityService _identityService;

    /// <summary>
    /// List all Import Folders
    /// </summary>
    /// <returns></returns>
    [HttpGet]
    public ActionResult<List<ImportFolder>> GetAllImportFolders()
    {
        return RepoFactory.ImportFolder.GetAll().Select(a => new ImportFolder(a)).ToList();
    }

    /// <summary>
    /// Add an Import Folder. Does not run import on the folder, so you must scan it yourself.
    /// </summary>
    /// <returns>ImportFolder with generated values like ID</returns>
    [Authorize("admin")]
    [HttpPost]
    public ActionResult<ImportFolder> AddImportFolder([FromBody] ImportFolder folder)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        if (string.IsNullOrEmpty(folder.Path))
            return ValidationProblem("Path not provided. Import Folders must be a location that exists on the server.", nameof(folder.Path));

        folder.Path = folder.Path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (folder.Path[^1] != Path.DirectorySeparatorChar)
            folder.Path += Path.DirectorySeparatorChar;
        if (!Directory.Exists(folder.Path))
            return ValidationProblem("Path does not exist. Import Folders must be a location that exists on the server.", nameof(folder.Path));

        if (RepoFactory.ImportFolder.GetAll().ExceptBy([folder.ID], iF => iF.ImportFolderID).Any(iF => folder.Path.StartsWith(iF.ImportFolderLocation, StringComparison.OrdinalIgnoreCase) || iF.ImportFolderLocation.StartsWith(folder.Path, StringComparison.OrdinalIgnoreCase)))
            return ValidationProblem("Unable to nest an import folder within another import folder.");

        try
        {
            var import = folder.GetServerModel();

            var newFolder = RepoFactory.ImportFolder.SaveImportFolder(import);

            return new ImportFolder(newFolder);
        }
        catch (Exception e)
        {
            return InternalError(e.Message);
        }
    }

    /// <summary>
    /// Get the <see cref="ImportFolder"/> by the given <paramref name="folderID"/>.
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <returns></returns>
    [HttpGet("{folderID}")]
    public ActionResult<ImportFolder> GetImportFolderByFolderID([FromRoute, Range(1, int.MaxValue)] int folderID)
    {
        var folder = RepoFactory.ImportFolder.GetByID(folderID);
        if (folder == null)
        {
            return NotFound("Folder not found.");
        }

        return new ImportFolder(folder);
    }

    /// <summary>
    /// Patch the <see cref="ImportFolder"/> by the given <paramref name="folderID"/> using JSON Patch.
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <param name="patch">JSON Patch document</param>
    /// <returns></returns>
    [Authorize("admin")]
    [HttpPatch("{folderID}")]
    public ActionResult PatchImportFolderByFolderID([FromRoute, Range(1, int.MaxValue)] int folderID,
        [FromBody] JsonPatchDocument<ImportFolder> patch)
    {
        if (patch == null)
        {
            return ValidationProblem("Invalid JSON Patch document.");
        }

        var existing = RepoFactory.ImportFolder.GetByID(folderID);
        if (existing == null)
        {
            return NotFound("Folder not found.");
        }

        var patchModel = new ImportFolder(existing);
        patch.ApplyTo(patchModel, ModelState);
        if (!TryValidateModel(patchModel))
            return ValidationProblem(ModelState);

        var serverModel = patchModel.GetServerModel();
        RepoFactory.ImportFolder.SaveImportFolder(serverModel);

        return Ok();
    }

    /// <summary>
    /// Edit Import Folder. This replaces all values. 
    /// </summary>
    /// <returns></returns>
    [Authorize("admin")]
    [HttpPut]
    public ActionResult EditImportFolder([FromBody] ImportFolder folder)
    {
        if (string.IsNullOrEmpty(folder.Path))
            ModelState.AddModelError(nameof(folder.Path), "Path not provided. Import Folders must be a location that exists on the server.");

        folder.Path = folder.Path?.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar) ?? string.Empty;
        if (folder.Path[^1] != Path.DirectorySeparatorChar)
            folder.Path += Path.DirectorySeparatorChar;
        if (!string.IsNullOrEmpty(folder.Path) && !Directory.Exists(folder.Path))
            ModelState.AddModelError(nameof(folder.Path), "Path does not exist. Import Folders must be a location that exists on the server.");

        if (RepoFactory.ImportFolder.GetAll().ExceptBy([folder.ID], iF => iF.ImportFolderID)
            .Any(iF => folder.Path.StartsWith(iF.ImportFolderLocation, StringComparison.OrdinalIgnoreCase) || iF.ImportFolderLocation.StartsWith(folder.Path, StringComparison.OrdinalIgnoreCase)))
            ModelState.AddModelError(nameof(folder.Path), "Unable to nest an import folder within another import folder.");

        if (folder.ID == 0)
            ModelState.AddModelError(nameof(folder.ID), "ID missing. If this is a new Folder, then use POST.");
        else if (RepoFactory.ImportFolder.GetByID(folder.ID) == null)
            ModelState.AddModelError(nameof(folder.ID), "ID invalid. If this is a new Folder, then use POST.");

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        RepoFactory.ImportFolder.SaveImportFolder(folder.GetServerModel());

        return Ok();
    }

    /// <summary>
    /// Delete an Import Folder
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <param name="removeRecords">If this is false, then VideoLocals, DuplicateFiles, and several other things will be left intact. This is for migration of files to new locations.</param>
    /// <param name="updateMyList">Pretty self explanatory. If this is true, and <paramref name="removeRecords"/> is true, then it will update the list status</param>
    /// <returns></returns>
    [Authorize("admin")]
    [HttpDelete("{folderID}")]
    public async Task<ActionResult> DeleteImportFolderByFolderID([FromRoute, Range(1, int.MaxValue)] int folderID, [FromQuery] bool removeRecords = true,
        [FromQuery] bool updateMyList = true)
    {
        if (!removeRecords)
        {
            // These are annoying to clean up later, so do it now. We can easily recreate them.
            RepoFactory.ImportFolder.Delete(folderID);
            return Ok();
        }

        var importFolder = RepoFactory.ImportFolder.GetByID(folderID);
        if (importFolder == null)
            return NotFound("Folder not found.");

        var errorMessage = await _actionService.DeleteImportFolder(importFolder.ImportFolderID, updateMyList);
        if (!string.IsNullOrEmpty(errorMessage))
            return InternalError(errorMessage);

        return Ok();
    }

    /// <summary>
    /// Scan a Specific Import Folder. This checks ALL files, not just new ones. Good for cleaning up files in strange states and making drop folders retry moves 
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <returns></returns>
    [HttpGet("{folderID}/Scan")]
    public async Task<ActionResult> ScanImportFolderByFolderID([FromRoute, Range(1, int.MaxValue)] int folderID)
    {
        var folder = RepoFactory.ImportFolder.GetByID(folderID);
        if (folder == null)
            return NotFound("Folder not found");

        await _actionService.RunImport_ScanFolder(folderID);
        return Ok();
    }

    #region Identity

    /// <summary>
    /// Marks the folder as waiting for the identity the user picks by hand.
    /// Scanning is paused until the identity is confirmed.
    /// </summary>
    [Authorize("admin")]
    [HttpPost("{folderID}/Identity/Pending")]
    public ActionResult SetIdentityPending([FromRoute, Range(1, int.MaxValue)] int folderID)
    {
        var folder = RepoFactory.ImportFolder.GetByID(folderID);
        if (folder == null)
            return NotFound("Folder not found.");

        if (folder.IdentityState == Shoko.Models.Server.ImportFolder.IdentityStateConfirmed)
            return ValidationProblem("The identity of this folder is already confirmed and cannot be changed.");

        folder.IdentityState = Shoko.Models.Server.ImportFolder.IdentityStatePending;
        RepoFactory.ImportFolder.SaveImportFolder(folder);
        return Ok();
    }

    /// <summary>
    /// Previews the pairing between a TMDB show and the selected AniDB anime
    /// before a folder exists, for the picker in the add dialog.
    /// </summary>
    /// <param name="body">The TMDB show and the AniDB anime, in the order the show plays them.</param>
    [Authorize("admin")]
    [HttpPost("Identity/Preview")]
    public ActionResult<ImportFolderIdentityService.Preview> PreviewIdentityWithoutFolder(
        [FromBody] IdentityInputBody body)
    {
        try
        {
            return _identityService.GetPreview(body.TmdbShowID, body.AniDBAnimeIDs);
        }
        catch (Exception ex)
        {
            return ValidationProblem(ex.Message);
        }
    }

    /// <summary>
    /// Previews the pairing between a TMDB show and the selected AniDB anime,
    /// in order, before the identity is confirmed.
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <param name="body">The TMDB show and the AniDB anime, in the order the show plays them.</param>
    [Authorize("admin")]
    [HttpPost("{folderID}/Identity/Preview")]
    public ActionResult<ImportFolderIdentityService.Preview> PreviewIdentity(
        [FromRoute, Range(1, int.MaxValue)] int folderID,
        [FromBody] IdentityInputBody body)
    {
        var folder = RepoFactory.ImportFolder.GetByID(folderID);
        if (folder == null)
            return NotFound("Folder not found.");

        try
        {
            return _identityService.GetPreview(body.TmdbShowID, body.AniDBAnimeIDs);
        }
        catch (Exception ex)
        {
            return ValidationProblem(ex.Message);
        }
    }

    /// <summary>
    /// Confirms the identity of the folder. The identity of a folder can only
    /// be set once; use the reset endpoint to start over.
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <param name="body">The TMDB show and the AniDB anime, in the order the show plays them.</param>
    [Authorize("admin")]
    [HttpPost("{folderID}/Identity")]
    public ActionResult<ImportFolder> ConfirmIdentity(
        [FromRoute, Range(1, int.MaxValue)] int folderID,
        [FromBody] IdentityInputBody body)
    {
        try
        {
            var series = _identityService.Confirm(folderID, body.TmdbShowID, body.AniDBAnimeIDs, body.TakeOver);
            var folder = RepoFactory.ImportFolder.GetByID(folderID);
            if (folder != null && folder.IdentityState == Shoko.Models.Server.ImportFolder.IdentityStateConfirmed)
                _ = _actionService.RunImport_ScanFolder(folderID);

            return new ImportFolder(folder!);
        }
        catch (Exception ex)
        {
            return ValidationProblem(ex.Message);
        }
    }

    /// <summary>
    /// Confirms the identity of the folder as an AniDB anime picked by hand,
    /// and builds the series and its episodes from that anime.
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    /// <param name="body">The AniDB anime.</param>
    [Authorize("admin")]
    [HttpPost("{folderID}/Identity/AniDB")]
    public async Task<ActionResult<ImportFolder>> ConfirmAniDBIdentity(
        [FromRoute, Range(1, int.MaxValue)] int folderID,
        [FromBody] AniDBIdentityInputBody body)
    {
        try
        {
            await _identityService.ConfirmAniDB(folderID, body.AniDBAnimeID, body.TmdbShowID);
            var folder = RepoFactory.ImportFolder.GetByID(folderID);
            if (folder is { IdentityState: Shoko.Models.Server.ImportFolder.IdentityStateConfirmed })
                _ = _actionService.RunImport_ScanFolder(folderID);

            return new ImportFolder(folder!);
        }
        catch (Exception ex)
        {
            return ValidationProblem(ex.Message);
        }
    }

    /// <summary>
    /// Destroys the identity of the folder and everything it created. Files are
    /// detached, never deleted from disk.
    /// </summary>
    /// <param name="folderID">Import Folder ID</param>
    [Authorize("admin")]
    [HttpDelete("{folderID}/Identity")]
    public ActionResult ResetIdentity([FromRoute, Range(1, int.MaxValue)] int folderID)
    {
        try
        {
            _identityService.Reset(folderID);
            return Ok();
        }
        catch (Exception ex)
        {
            return ValidationProblem(ex.Message);
        }
    }

    /// <summary>
    /// The AniDB anime that makes up the identity.
    /// </summary>
    public class AniDBIdentityInputBody
    {
        /// <summary>The AniDB anime id.</summary>
        [Required]
        [Range(1, int.MaxValue)]
        public int AniDBAnimeID { get; set; }

        /// <summary>
        /// Optional TMDB show to attach as a secondary source. It only contributes
        /// metadata and images; the episode numbering still follows AniDB.
        /// </summary>
        [Range(0, int.MaxValue)]
        public int TmdbShowID { get; set; }
    }

    /// <summary>
    /// The TMDB show and the AniDB anime, in order, that make up the identity.
    /// </summary>
    public class IdentityInputBody
    {
        /// <summary>The TMDB show id.</summary>
        [Required]
        [Range(1, int.MaxValue)]
        public int TmdbShowID { get; set; }

        /// <summary>The AniDB anime ids, in the order the show plays them.</summary>
        [Required]
        [MinLength(1)]
        public List<int> AniDBAnimeIDs { get; set; } = [];

        /// <summary>
        /// Remove the Shoko series the selected anime may already have, so the
        /// TMDB-identified series can take their place. Files stay on disk.
        /// </summary>
        public bool TakeOver { get; set; }
    }

    #endregion

    public ImportFolderController(ISettingsProvider settingsProvider, ActionService actionService, ImportFolderIdentityService identityService) : base(settingsProvider)
    {
        _actionService = actionService;
        _identityService = identityService;
    }
}

