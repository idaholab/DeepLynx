import "./app/globals.css";
import "react-loading-skeleton/dist/skeleton.css";
import "shepherd.js/dist/css/shepherd.css";
import "../styles/shepherd-theme.css";
import "katex/dist/katex.min.css";

import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router-dom";
import ClientProviders from "./app/contexts/ClientProviders";
import { router } from "./router";

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <ClientProviders>
      <RouterProvider router={router} />
    </ClientProviders>
  </StrictMode>,
);
