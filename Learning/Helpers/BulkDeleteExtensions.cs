using LearningBackendAPI.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace LearningBackendAPI.Helpers
{
    public static class BulkDeleteExtensions
    {
        public const int MaxIds = 100;

        /// <summary>
        /// Runs a single-id delete for every id and reports which were deleted and which failed (with the reason).
        /// The same rules as the single DELETE apply to each id, since deleteOne is that same service call.
        /// </summary>
        public static async Task<IActionResult> BulkDeleteAsync(
            this ControllerBase controller,
            ResponseHelper responseHelper,
            BulkDeleteRequest? request,
            Func<string, Task> deleteOne,
            string noun)
        {
            var ids = (request?.Ids ?? new List<string>())
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .Select(i => i.Trim())
                .Distinct()
                .ToList();

            if (ids.Count == 0)
            {
                return controller.BadRequest(responseHelper.BadRequest<object>("Send at least one id in \"ids\""));
            }
            if (ids.Count > MaxIds)
            {
                return controller.BadRequest(responseHelper.BadRequest<object>($"At most {MaxIds} ids can be deleted in one call"));
            }

            var result = new BulkDeleteResult();
            foreach (var id in ids)
            {
                try
                {
                    await deleteOne(id);
                    result.Deleted.Add(id);
                }
                catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
                {
                    result.Failed.Add(new BulkDeleteFailure { Id = id, Reason = ex.Message });
                }
                catch (Exception ex)
                {
                    // Unexpected: log it, but don't leak the details; the rest of the ids still go ahead
                    var logger = controller.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("BulkDelete");
                    logger.LogError(ex, "Bulk delete of {Noun} {Id} failed", noun, id);
                    result.Failed.Add(new BulkDeleteFailure { Id = id, Reason = "Unexpected error" });
                }
            }

            return controller.Ok(responseHelper.Success(result, $"{result.Deleted.Count} {noun}(s) deleted, {result.Failed.Count} failed"));
        }

        // For services whose delete returns false instead of throwing
        public static Func<string, Task> OrFail(this Func<string, Task<bool>> delete, string noun)
        {
            return async id =>
            {
                if (!await delete(id))
                {
                    throw new InvalidOperationException($"Failed to delete {noun}");
                }
            };
        }
    }
}
