# IMS Frontend

React 19, Vite, TypeScript, Tailwind. Same layout as the HRCMS frontend.

```
npm install
npm run dev      # http://localhost:3100, /api is forwarded to http://localhost:5080
npm run build    # type check and production build into dist/
```

Start the backend first (see `../ims-backend/README.md`). `IMS_API_URL` changes the dev proxy target.
For production, serve `dist/` and the API from one host, or set `VITE_API_BASE_URL` at build time and add the site to `Cors:AllowedOrigins` of the API.
The web server must return `index.html` for unknown paths.

| Folder | Content |
|---|---|
| `src/app` | config, layout and menu, router and guards |
| `src/features/<module>` | pages, types and components of one module |
| `src/components/ui` | buttons, forms, dialogs, tables |
| `src/components/common` | approval, print and master-table building blocks |
| `src/shared` | API client, types, formatting, Excel export |
| `src/hooks` | data and permission hooks |

`menuConfig.ts` is the single list of which permission opens which page. The API enforces every permission itself.
Print / PDF uses the browser print dialog ("Save as PDF").
