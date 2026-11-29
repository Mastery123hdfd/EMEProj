@echo off

if not exist counter.txt echo 4 > counter.txt

set /p counter=<counter.txt

set /a counter+=1

echo %counter% > counter.txt

git add .
git commit -m "Checkpoint %counter%"
git push -u origin master