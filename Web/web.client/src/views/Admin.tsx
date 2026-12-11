import React, { Suspense, useEffect, useState } from 'react';
import { Outlet, Link, useLocation } from 'react-router-dom';
import './Admin.css';
import { useAuth } from '../hooks/useAuth';
import { parseSessionRoles } from '../utils/roles';
import { ADMIN_PAGES, getAdminPageTitle } from '../utils/adminPages';

const SIDEBAR_EXPANDED_KEY = 'admin.sidebar.expanded';

const Admin: React.FC = () => {
  const location = useLocation();
  const { session } = useAuth();
  const { isAdmin } = parseSessionRoles(session?.roles);
  const [isExpanded, setIsExpanded] = useState<boolean>(() => {
    const saved = localStorage.getItem(SIDEBAR_EXPANDED_KEY);
    return saved === null ? true : saved === 'true';
  });

  useEffect(() => {
    localStorage.setItem(SIDEBAR_EXPANDED_KEY, String(isExpanded));
  }, [isExpanded]);

  const handlePinToggle = () => {
    setIsExpanded((prev) => !prev);
  };

  // Only show menu items allowed for the current role. Custodians see the pages that are not admin-only.
  const menuItems = ADMIN_PAGES.filter((page) => isAdmin || !page.adminOnly);

  const pageTitle = getAdminPageTitle(location.pathname);

  // The browser tab names the admin page, such as "Server Health - Train Tracker", and goes back when admin is left.
  useEffect(() => {
    const previousTitle = document.title;
    document.title = pageTitle;
    return () => {
      document.title = previousTitle;
    };
  }, [pageTitle]);

  return (
    <div className="admin-layout">
      <aside className={`admin-sidebar ${isExpanded ? 'expanded' : 'collapsed'}`}>
        <div className="admin-sidebar-controls">
          <button
            type="button"
            className={`sidebar-pin-btn ${isExpanded ? 'expanded' : 'collapsed'}`}
            onClick={handlePinToggle}
            aria-label={isExpanded ? 'Collapse menu' : 'Expand menu'}
            title={isExpanded ? 'Collapse menu' : 'Expand menu'}
          >
            <span className="pin-icon" aria-hidden="true">📌</span>
          </button>
        </div>
        <nav className="admin-nav">
          <ul>
            {menuItems.map((item) => (
              <li key={item.path}>
                <Link
                  to={item.path}
                  className={location.pathname === item.path ? 'active' : ''}
                  aria-label={!isExpanded ? item.label : undefined}
                  data-menu-label={item.label}
                >
                  <span
                    className="menu-icon"
                    aria-label={!isExpanded ? item.label : undefined}
                  >
                    {item.icon}
                  </span>
                  <span className="menu-label">{item.label}</span>
                </Link>
              </li>
            ))}
          </ul>
        </nav>
      </aside>
      <main className="admin-content">
        {/* Each admin page downloads the first time it is opened; the sidebar stays in place meanwhile. */}
        <Suspense fallback={null}>
          <Outlet />
        </Suspense>
      </main>
    </div>
  );
};

export default Admin;
