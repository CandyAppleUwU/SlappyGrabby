# The props' models

One file for each prop, called after what's in it. The plugin downloads them by itself from the release `props`. They aren't in the plugin's zip, and not in git either: `tests\assets.ps1` gets them into `props/`.

After a prop has changed or a new one is there:

```
dotnet run -c Release --project tools/PropPieces -- split <RpProps.zip> props source/Props
dotnet run -c Release --project tools/PropPieces -- check props source/Props
```

The first writes a file for what's new or different, and `source/Props`, the list that comes with the plugin. Put the new files into the release `props` first (Edit, attach them, Update release), then commit the list: `publish.yml` publishes nothing while one is missing.

`... -- join props source/Props RpProps.zip` makes the one zip out of them again, to work on. `... -- tidy props source/Props/props.list` deletes the files here that no list has any more. The release keeps them, because older versions of the plugin still ask for theirs.
