# Starts the Angular dev server (http://localhost:4300) with the /api proxy to the backend on :5100.
# (Port 4300 is used because another project already occupies 4200 on this machine.)
. "$PSScriptRoot\env.ps1"
Set-Location "$PSScriptRoot\client"
npm start
