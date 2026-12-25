using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using SmartCertify.Application;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Application.Services;
using System.Security.Claims;
using UglyToad.PdfPig.Content;
using static SmartCertify.Application.Exceptions.AppExceptions;

namespace SmartCertify.API.StudyMaterials
{


  // handles when a user uploads some file from the UI , IformFile is a representation of the file being uploaded
    public class UploadStudyMaterialRequest
    {
        public IFormFile? File { get; set; } 
    }

    [Route("api/study-materials")]
    [ApiController]
    [Authorize]
    public class StudyMaterialController(IAiHealthService aiHealth ,  IStudyMaterialService service, IOptions<StudyMaterialsOptions> options) : ControllerBase
    {
        
        // expression-bodied property 
        // Your AuthService puts the user's Guid in ClaimTypes.NameIdentifier

        private Guid? CurrentUserId=>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;

        /// Is Ollama running and are the models installed? Call this first on the new machine.
        [HttpGet("ai-status")]
        public async Task<ActionResult<AiHealthDto>> GetAIStatus(CancellationToken ct)
        =>Ok (await aiHealth.CheckAsync(ct));

        [HttpPost]
        [Consumes("multipart/form-data")]
        [EnableRateLimiting("ai")]                 // each upload starts paid AI work
        public async Task<ActionResult<StudyDocumentDto>> UploadStudyMaterial([FromForm] UploadStudyMaterialRequest request, CancellationToken ct)
        {   
            // pattern matching with a type pattern and variable declaration.
            if(CurrentUserId is not Guid userId) return Unauthorized("User ID not found in claims.");

             var file=request.File;
             if(file is null || file.Length==0) return BadRequest("No file uploaded. Please choose a file to upload.");
             if(!file.FileName.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))
             {
                return BadRequest("Invalid file type. Only PDF files are allowed.");
             }
             // limit comes from appsettings.json → "StudyMaterials:MaxUploadMb"
             var maxFileSize=options.Value.MaxUploadMb*1024L*1024L;
             if(file.Length>maxFileSize)
             {
                return BadRequest($"File size exceeds the {options.Value.MaxUploadMb} MB limit.");
             }

            try
            {
             await using var stream=file.OpenReadStream();
             var created=await service.UploadAsync(userId,file.FileName,stream,ct);
                         // 202 Accepted = "received, processing in the background"
            return AcceptedAtAction(nameof(GetDocumentById), new { id = created.Id }, created);
        }
        catch (BadRequestException ex)
        {
            return BadRequest(ex.Message);
        }

     }
    
    /// The user's documents, newest first, one page at a time.
    /// First page: GET api/study-materials?pageSize=10 → next page: ?cursor={nextCursor}&pageSize=10
    [HttpGet]
     public async Task<ActionResult<CursorPage<StudyDocumentDto>>> GetDocuments(
        [FromQuery] int? cursor, [FromQuery] int pageSize = 10, CancellationToken ct = default)
     {
        if(CurrentUserId is not Guid userId) return Unauthorized();
        return Ok(await service.GetDocumentsAsync(userId, cursor, pageSize, ct));
     }

     /// Deletes a finished or failed document (and its chunks).
     [HttpDelete("{id:int}")]
     public async Task<IActionResult> DeleteDocument(int id, CancellationToken ct)
     {
        if(CurrentUserId is not Guid userId) return Unauthorized();
        return await service.DeleteAsync(userId, id, ct) ? NoContent() : NotFound();
     }

     [HttpGet("{id:int}")]
     public async Task<ActionResult<StudyDocumentDto>> GetDocumentById(int id,CancellationToken ct)
        {
            if(CurrentUserId is not Guid userId) return Unauthorized();
            var document=await service.GetDocumentAsync(userId,id,ct);
            return document is null ? NotFound() : Ok(document);
        }

     /// Download the finished roadmap as a printable PDF study guide.
     [HttpGet("{id:int}/roadmap/pdf")]
     public async Task<IActionResult> DownloadRoadmapPdf(int id, [FromServices] IRoadmapPdfExporter exporter, CancellationToken ct)
        {
            if(CurrentUserId is not Guid userId) return Unauthorized();

            var document=await service.GetDocumentAsync(userId,id,ct);   // also checks the document belongs to this user
            if(document is null) return NotFound();
            if(document.Roadmap is null) return Conflict($"The roadmap is not ready yet (status: {document.Status}).");

            var pdf=exporter.Export(document.Roadmap,document.FileName);
            var downloadName=$"{Path.GetFileNameWithoutExtension(document.FileName)}-roadmap.pdf";
            return File(pdf,"application/pdf",downloadName);   // sets Content-Disposition: attachment; filename=...
        }

     /// Re-run a document whose processing Failed (e.g. Gemini rate limit, Ollama was not running).
     [HttpPost("{id:int}/retry")]
     [EnableRateLimiting("ai")]
     public async Task<ActionResult<StudyDocumentDto>> Retry(int id, CancellationToken ct)
        {
            if(CurrentUserId is not Guid userId) return Unauthorized();
            try
            {
                var document=await service.RetryAsync(userId,id,ct);
                return document is null ? NotFound() : Accepted(document);
            }
            catch (BadRequestException ex)
            {
                return BadRequest(ex.Message);
            }
        }
  }
}

