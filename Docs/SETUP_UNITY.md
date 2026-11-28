# Как открыть проект в Unity (Clean State)

Архив — это содержимое проекта, но не готовый Unity-проект: в нём нет папки ProjectSettings, поэтому Unity Hub пишет «Please add a valid project». Нужно создать проект в Hub и перенести в него файлы.

1. Unity Hub → New project → Unity 6.3 LTS → шаблон «2D (Built-in)» или «Universal 2D». Имя: CleanState. Путь без пробелов, например D:\Games\CleanState.
2. Закрой Unity (когда проект создался).
3. Из архива скопируй в папку проекта с заменой: Assets\, .claude\, CLAUDE.md, README.md, Docs\, Tools\.
4. Файл Packages\manifest.json НЕ заменяй целиком. Открой оба и добавь в свой manifest в "dependencies" недостающие строки:
   com.unity.inputsystem 1.14.0, com.unity.nuget.newtonsoft-json 3.2.1, com.unity.test-framework 1.4.6, com.unity.modules.imgui 1.0.0, com.unity.modules.physics2d 1.0.0, com.unity.modules.screencapture 1.0.0, com.unity.modules.unitywebrequest 1.0.0.
5. Открой проект. Если Unity спросит про новый Input System, нажми Yes (перезапуск).
6. Скопируй сюда текст ошибок из Console, если они будут. Меню Clean State → Create Main Scene, затем Play.
7. git init и первый коммит: чтобы можно было откатиться.
