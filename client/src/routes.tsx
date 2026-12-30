import { createBrowserRouter, Outlet, ScrollRestoration } from "react-router";
import { AddPage } from "./pages/AddPage";
import { BackupsPage } from "./pages/BackupsPage";
import { EditPage } from "./pages/EditPage";
import { HomePage } from "./pages/HomePage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { OrnamentPage } from "./pages/OrnamentPage";
import { SecurityPage } from "./pages/SecurityPage";
import { UsersPage } from "./pages/UsersPage";

/** The secret follows a #, which browsers never send to servers. App.tsx shows this page. */
export const setPasswordPath = "/set-password";

function Layout() {
  return (
    <>
      <Outlet />
      <ScrollRestoration />
    </>
  );
}

export const createAppRouter = () =>
  createBrowserRouter([
    {
      element: <Layout />,
      children: [
        { path: "/", element: <HomePage /> },
        { path: "/add", element: <AddPage /> },
        { path: "/ornaments/:id", element: <OrnamentPage /> },
        { path: "/ornaments/:id/edit", element: <EditPage /> },
        { path: "/security", element: <SecurityPage /> },
        { path: "/users", element: <UsersPage /> },
        { path: "/backups", element: <BackupsPage /> },
        { path: setPasswordPath, element: null },
        { path: "*", element: <NotFoundPage /> },
      ],
    },
  ]);
