# Solution notes

## Library choice

We went with `Microsoft.Extensions.AI`, Microsoft's official package, which they still keep up to date regularly.
It seems to have been a decent choice. Given more time, I would have researched this more and looked at a few more of my
options, maybe even checked whether a community package was being maintained regularly by well-known people in the community.

## Understanding the code

OOP isn't something I deal with very often, so this project is a bit confusing to some degree, especially managing the
files and knowing whether the quality of the code is at a respectable level.

Given more time, I would have gone through each file more rigorously and understood everything end to end in a lot more
detail.

## Given more time

### CI and providers

I would have liked to adapt the CI pipeline or workflow to use more providers, to test which is the most efficient.
Thankfully, GitHub was good enough for this.

### Testing on a real project

I'd have liked to find an existing C# project where I could push this a bit more to its limits, rather than only
reviewing our own code, where we sabotaged certain files on purpose so it would respond with "needs changes".

### Traces

One thing I'm happy we built is the traces, but I would have drilled down into it more. It's a little messy. It gets the
job done, but I would definitely have worked harder on it.

### The golden dataset

A pretty big focal point of an AI project is the quality of the data you work with: your evaluation dataset, or
"golden dataset". I took a pretty rough approach by telling Claude to go to Stack Overflow and find some common issues.
That isn't a great evaluation harness, but it's a start. Otherwise, I would have found existing projects, checked their
code reviews, found something more attuned to this project, and created a much better quality golden dataset to work with.

### The agent's skills

I would have wanted to make the skills we built for the agent a lot better. I would have liked QA agents that crawl more
of the code base, and, if we had a VM, have it run on the VM and do its own proofing.

I would also have wanted different models to attack different parts of the code base. Generally, you want two to three
models to go through a code base, so something like a workflow or a graph that uses different models with different
skills to get different parts of the code base quite refined.
