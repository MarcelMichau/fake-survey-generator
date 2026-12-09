using FakeSurveyGenerator.Worker;
using FakeSurveyGenerator.Worker.Jobs;

if (args is ["job", var job, ..])
{
    return await WorkerJobs.RunAsync(job, args[2..]);
}

await WorkerHost.CreateBuilder(args).Build().RunAsync();
return 0;
