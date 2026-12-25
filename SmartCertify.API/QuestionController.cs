using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;

namespace SmartCertify.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]       // students get questions only through an exam (api/exams)
    public class QuestionController : ControllerBase
    {
       private readonly IQuestionService _service;
        public QuestionController(IQuestionService questionService)
        {
            _service = questionService;
        }

       
        [HttpGet]
        public async Task<ActionResult<IEnumerable<QuestionDto>>> GetQuestions()
        {
            return Ok(await _service.GetAllQuestionsAsync());
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<QuestionDto>> GetQuestion(int id)
        {
            var question = await _service.GetQuestionByIdAsync(id);
            if (question == null)
            {
                return NotFound();
            }
            return Ok(question);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<QuestionDto>> AddQuestion([FromBody] CreateQuestionDto dto)
        {
            var created = await _service.AddQuestionAsync(dto);
            return CreatedAtAction(nameof(GetQuestion), new { id = created.QuestionId }, created);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateQuestion(int id, [FromBody] UpdateQuestionDto    dto)
        {
            await _service.UpdateQuestionAsync(id, dto);
            return NoContent();
        }
       
    }
}
